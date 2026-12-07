using Android.Content;
using Android.Provider;

namespace BydShare.Sender.Cast;

public sealed class AndroidCastController : ICastController
{
    public CastState State => CastStatus.State;
    public string StatusMessage => CastStatus.Message;

    public event Action? StateChanged
    {
        add => CastStatus.Changed += value;
        remove => CastStatus.Changed -= value;
    }

    public void Start() => MainActivity.Current?.RequestCast();

    public void Stop() => MainActivity.Current?.StopCast();

    public IReadOnlyList<string> GetLocalAddresses() => LocalAddresses.Get();

    public bool IsAccessibilityEnabled => AccessibilityStatus.IsEnabled(Android.App.Application.Context);

    public void OpenAccessibilitySettings()
    {
        var intent = new Intent(Settings.ActionAccessibilitySettings).AddFlags(ActivityFlags.NewTask);
        Android.App.Application.Context.StartActivity(intent);
    }

    public bool AudioEnabled
    {
        get => AppSettings.AudioEnabled;
        set => AppSettings.AudioEnabled = value;
    }

    public bool ListenOnLaunch
    {
        get => AppSettings.ListenOnLaunch;
        set => AppSettings.ListenOnLaunch = value;
    }
}
