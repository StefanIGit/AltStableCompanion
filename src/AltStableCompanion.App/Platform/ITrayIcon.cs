namespace AltStableCompanion.App.Platform;

internal interface ITrayIcon : IDisposable
{
    bool Present { get; }
    event Action? Activated;
    event Action<bool>? PresenceChanged;
    void SetIcon(byte[] icon);
    void SetTip(string tip);
    bool ShowBalloon(string title, string text);
}
