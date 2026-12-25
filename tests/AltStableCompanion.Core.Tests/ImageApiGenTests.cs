using System.Net;
using System.Text;
using AltStableCompanion.Core;

namespace AltStableCompanion.Core.Tests;

public class ImageApiGenTests
{
    private sealed class Reply(HttpStatusCode status, string json, Action<HttpRequestMessage>? inspect = null) : HttpMessageHandler
    {
        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            inspect?.Invoke(request);
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private static CodexJob Job(string reference) =>
        new("A realistic fantasy game character", reference, "image-model", "low", TimeSpan.FromSeconds(30));

    [Fact]
    public async Task Sends_the_cropped_png_to_the_configured_image_edits_api_and_reads_base64_png()
    {
        using var t = new TempInstall();
        var reference = Path.Combine(t.Root, "reference.png");
        PngCodec.Write(reference, TestData.Solid(3, 4, 10, 20, 30));
        var png = File.ReadAllBytes(reference);
        HttpRequestMessage? observed = null;
        var handler = new Reply(HttpStatusCode.OK,
            $$"""{"data":[{"b64_json":"{{Convert.ToBase64String(png)}}"}]}""",
            request => observed = request);

        var result = await new ImageApiGen(new HttpClient(handler)).GenerateAsync(
            Job(reference), "https://images.example/v1/", "api-secret", CancellationToken.None);

        Assert.True(result.Ok, result.Failure);
        Assert.Equal(png, result.Png);
        Assert.Equal(HttpMethod.Post, observed!.Method);
        Assert.Equal("https://images.example/v1/images/edits", observed.RequestUri!.ToString());
        Assert.Equal("Bearer", observed.Headers.Authorization!.Scheme);
        Assert.Equal("api-secret", observed.Headers.Authorization.Parameter);
        Assert.Contains("name=model", handler.RequestBody);
        Assert.Contains("image-model", handler.RequestBody);
        Assert.Contains("name=prompt", handler.RequestBody);
        Assert.Contains("A realistic fantasy game character", handler.RequestBody);
        Assert.DoesNotContain("name=response_format", handler.RequestBody);
        Assert.Contains("filename=portrait.png", handler.RequestBody);
    }

    [Fact]
    public async Task Sends_OpenCode_edits_using_the_documented_image_array_multipart_field()
    {
        using var t = new TempInstall();
        var reference = Path.Combine(t.Root, "reference.png");
        PngCodec.Write(reference, TestData.Solid(3, 4, 10, 20, 30));
        HttpRequestMessage? observed = null;
        var handler = new Reply(HttpStatusCode.OK, """{"data":[{"b64_json":"AQID"}]}""",
            request => observed = request);

        var result = await new ImageApiGen(new HttpClient(handler)).GenerateOpenCodeAsync(
            Job(reference), Settings.DefaultEnhanceOpenCodeBaseUrl, "opencode-key", CancellationToken.None);

        Assert.True(result.Ok, result.Failure);
        Assert.Equal(new byte[] { 1, 2, 3 }, result.Png);
        Assert.Equal("https://opencode.ai/inference/openai/v1/images/edits", observed!.RequestUri!.ToString());
        Assert.Contains("name=\"image[]\"", handler.RequestBody);
        Assert.Contains("name=model", handler.RequestBody);
        Assert.Contains("name=prompt", handler.RequestBody);
    }

    [Theory]
    [InlineData("https://images.example/v1", "https://images.example/v1/images/edits")]
    [InlineData("https://images.example/v1/images/edits", "https://images.example/v1/images/edits")]
    [InlineData("http://127.0.0.1:8000/v1", "http://127.0.0.1:8000/v1/images/edits")]
    public void Builds_a_safe_edits_endpoint(string baseUrl, string expected)
    {
        Assert.True(ImageApiGen.TryEndpoint(baseUrl, out var endpoint, out var problem), problem);
        Assert.Equal(expected, endpoint.ToString());
    }

    [Theory]
    [InlineData("http://images.example/v1")]
    [InlineData("file:///tmp/api")]
    [InlineData("https://images.example/v1?key=x")]
    [InlineData("https://user:password@images.example/v1")]
    public void Rejects_insecure_or_ambiguous_endpoint_urls(string baseUrl)
    {
        Assert.False(ImageApiGen.TryEndpoint(baseUrl, out _, out var problem));
        Assert.NotNull(problem);
    }

    [Fact]
    public async Task Authentication_errors_are_redacted_and_marked_account_level()
    {
        using var t = new TempInstall();
        var reference = Path.Combine(t.Root, "reference.png");
        File.WriteAllBytes(reference, [1, 2, 3]);
        var handler = new Reply(HttpStatusCode.Unauthorized,
            """{"error":{"message":"bad key: api-secret"}}""");

        var result = await new ImageApiGen(new HttpClient(handler)).GenerateAsync(
            Job(reference), "https://images.example/v1", "api-secret", CancellationToken.None);

        Assert.False(result.Ok);
        Assert.True(result.Account);
        Assert.DoesNotContain("api-secret", result.Failure);
        Assert.Contains("[redacted]", result.Failure);
    }

    [Fact]
    public void Api_key_is_encrypted_on_disk_and_can_be_removed()
    {
        using var t = new TempInstall();
        var data = Path.Combine(t.Root, "data");
        const string secret = "private-image-api-key";

        EnhanceApiKeyStore.Save(data, secret);

        var stored = File.ReadAllBytes(Path.Combine(data, "enhance-api-key.bin"));
        Assert.DoesNotContain(secret, Encoding.Latin1.GetString(stored));
        Assert.Equal(secret, EnhanceApiKeyStore.Load(data));
        EnhanceApiKeyStore.Remove(data);
        Assert.Null(EnhanceApiKeyStore.Load(data));
    }
}
