using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace AltStableCompanion.Core;

/// <summary>Generates one PNG through an OpenAI-compatible image edits endpoint.</summary>
public sealed class ImageApiGen(HttpClient http)
{
    public const int MaxResponseBytes = 32 * 1024 * 1024;
    public const string ConfiguredStatus = "OpenAI-compatible image API configured";

    public async Task<CodexResult> GenerateAsync(CodexJob job, string baseUrl, string apiKey, CancellationToken ct)
        => await GenerateAsync(job, baseUrl, apiKey, "image", ct);

    public async Task<CodexResult> GenerateOpenCodeAsync(CodexJob job, string baseUrl, string apiKey, CancellationToken ct)
        => await GenerateAsync(job, baseUrl, apiKey, "image[]", ct);

    private async Task<CodexResult> GenerateAsync(CodexJob job, string baseUrl, string apiKey, string imageField, CancellationToken ct)
    {
        if (!TryEndpoint(baseUrl, out var endpoint, out var endpointProblem))
            return new CodexResult(null, endpointProblem, "");
        if (string.IsNullOrWhiteSpace(apiKey))
            return new CodexResult(null, "no image API key is saved", "");
        try
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(job.Model), "model");
            form.Add(new StringContent(job.Prompt), "prompt");
            form.Add(new StringContent("1"), "n");
            var image = new ByteArrayContent(await File.ReadAllBytesAsync(job.ReferencePng, ct));
            image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(image, imageField, "portrait.png");
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = form };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                var error = await ReadLimitedAsync(response.Content, 64 * 1024, ct);
                var detail = ErrorMessage(error);
                if (detail.Length == 0) detail = $"HTTP {(int)response.StatusCode} ({response.ReasonPhrase})";
                detail = detail.Replace(apiKey, "[redacted]", StringComparison.Ordinal);
                var account = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.PaymentRequired
                    || (int)response.StatusCode == 429;
                return new CodexResult(null, "image API request failed: " + detail, detail) { Account = account };
            }

            var body = await ReadLimitedAsync(response.Content, MaxResponseBytes, ct);
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array
                || data.GetArrayLength() != 1 || data[0].ValueKind != JsonValueKind.Object)
                return new CodexResult(null, "image API returned no single image", "");
            var first = data[0];
            if (first.TryGetProperty("b64_json", out var encoded) && encoded.ValueKind == JsonValueKind.String
                && encoded.GetString() is { Length: > 0 } base64)
            {
                try { return new CodexResult(Convert.FromBase64String(base64), null, ""); }
                catch (FormatException) { return new CodexResult(null, "image API returned invalid base64", ""); }
            }
            return new CodexResult(null, "image API response did not contain b64_json", "");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new CodexResult(null, "cancelled", "");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or FormatException)
        {
            return new CodexResult(null, "image API request failed: " + ex.Message, "");
        }
    }

    public static bool TryEndpoint(string? baseUrl, out Uri endpoint, out string? problem)
    {
        endpoint = new Uri("about:blank");
        problem = null;
        if (!Uri.TryCreate(baseUrl?.Trim(), UriKind.Absolute, out var root)
            || (root.Scheme != Uri.UriSchemeHttps && !(root.Scheme == Uri.UriSchemeHttp && root.IsLoopback)))
        {
            problem = "the image API URL must use HTTPS (HTTP is allowed for localhost only)";
            return false;
        }
        if (root.Query.Length > 0 || root.Fragment.Length > 0 || root.UserInfo.Length > 0)
        {
            problem = "the image API base URL cannot contain credentials, a query or a fragment";
            return false;
        }
        var path = root.AbsolutePath.TrimEnd('/');
        endpoint = path.EndsWith("/images/edits", StringComparison.OrdinalIgnoreCase)
            ? root
            : new Uri(root.GetLeftPart(UriPartial.Authority) + path + "/images/edits");
        return true;
    }

    private static string ErrorMessage(byte[] body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var error))
            {
                if (error.ValueKind == JsonValueKind.Object
                    && error.TryGetProperty("message", out var message)
                    && message.ValueKind == JsonValueKind.String)
                    return message.GetString() ?? "";
                if (error.ValueKind == JsonValueKind.String) return error.GetString() ?? "";
            }
        }
        catch (JsonException) { }
        return Encoding.UTF8.GetString(body).Trim();
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpContent content, int limit, CancellationToken ct)
    {
        if (content.Headers.ContentLength is > 0 and var length && length > limit)
            throw new IOException($"image API response exceeds {limit / (1024 * 1024)} MB");
        await using var input = await content.ReadAsStreamAsync(ct);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        while (true)
        {
            var read = await input.ReadAsync(buffer, ct);
            if (read == 0) break;
            if (output.Length + read > limit)
                throw new IOException($"image API response exceeds {limit / (1024 * 1024)} MB");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }
}
