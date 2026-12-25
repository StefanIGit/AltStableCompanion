namespace AltStableCompanion.App.Platform;

internal interface ITrayIcon : IDisposable
{
    /// <summary>Whether the desktop confirmed the icon is available for hiding the window.</summary>
    bool Present { get; }
    event Action? Activated;
    event Action<bool>? PresenceChanged;
    void SetIcon(byte[] icon);
    void SetTip(string tip);
    bool ShowBalloon(string title, string text);
}
