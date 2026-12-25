using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace AltStableCompanion.App.Platform;

internal sealed class LinuxTrayIcon : ITrayIcon
{
    private readonly TrayIcon _icon;
    private readonly Func<IReadOnlyList<TrayMenuItem>> _menu;
    private byte[] _bytes;
    private string _tip;
    private bool _disposed;

    // Avalonia registers the icon with the desktop, but cannot tell whether a tray host
    // actually displays it. Never claim that hiding the only window is safe on Linux.
    public bool Present => false;
    public event Action? Activated;
    public event Action<bool>? PresenceChanged;

    public LinuxTrayIcon(byte[] ico, string tip, Func<IReadOnlyList<TrayMenuItem>> menu)
    {
        Dispatcher.UIThread.VerifyAccess();
        _bytes = ico;
        _tip = tip;
        _menu = menu;
        _icon = new TrayIcon
        {
            Icon = WindowIcon(ico),
            ToolTipText = tip,
            IsVisible = true,
        };
        _icon.Clicked += (_, _) => Activated?.Invoke();
        RebuildMenu();
        if (Application.Current is { } app)
            TrayIcon.GetIcons(app)?.Add(_icon);
    }

    public void SetIcon(byte[] icon)
    {
        if (_disposed || ReferenceEquals(icon, _bytes)) return;
        _bytes = icon;
        _icon.Icon = WindowIcon(icon);
    }

    public void SetTip(string tip)
    {
        if (_disposed || tip == _tip) return;
        _tip = tip;
        _icon.ToolTipText = tip;
    }

    public bool ShowBalloon(string title, string text)
    {
        if (_disposed) return false;
        // Avalonia 12 exposes no cross-desktop balloon API. The Linux notification
        // service is deliberately left to the shell; the tray remains usable.
        return false;
    }

    private void RebuildMenu()
    {
        var native = new NativeMenu();
        foreach (var item in _menu())
        {
            if (item.Text is null)
            {
                native.Items.Add(new NativeMenuItemSeparator());
                continue;
            }
            var nativeItem = new NativeMenuItem
            {
                Header = item.Text,
                IsChecked = item.Checked,
                IsEnabled = item.Enabled,
            };
            nativeItem.Click += (_, _) => item.Chosen?.Invoke();
            native.Items.Add(nativeItem);
        }
        _icon.Menu = native;
    }

    private static WindowIcon WindowIcon(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return new WindowIcon(new Bitmap(stream));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (Application.Current is { } app)
            TrayIcon.GetIcons(app)?.Remove(_icon);
        _icon.Dispose();
        PresenceChanged?.Invoke(false);
    }
}
