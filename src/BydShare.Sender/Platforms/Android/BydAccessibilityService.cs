using Android.AccessibilityServices;
using Android.App;
using Android.Content;
using Android.Runtime;
using Android.Views.Accessibility;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>
/// Executes remote touch/keys/text on the phone. The service reads no screen content except the focused
/// input field when text is typed on the car screen.
/// </summary>
[Service(Name = "com.bydshare.sender.BydAccessibilityService", Label = "BydShare", Exported = true,
    Permission = "android.permission.BIND_ACCESSIBILITY_SERVICE")]
[IntentFilter(["android.accessibilityservice.AccessibilityService"])]
[MetaData("android.accessibilityservice", Resource = "@xml/accessibility_service_config")]
public class BydAccessibilityService : AccessibilityService
{
    public static BydAccessibilityService? Instance { get; private set; }

    public static AccessibilityInputInjector? Injector { get; private set; }

    protected override void OnServiceConnected()
    {
        base.OnServiceConnected();
        Instance = this;
        Injector = new AccessibilityInputInjector(this);
        BydLog.D("Accessibility service connected");
    }

    public override bool OnUnbind(Intent? intent)
    {
        Injector = null;
        Instance = null;
        return base.OnUnbind(intent);
    }

    public override void OnAccessibilityEvent(AccessibilityEvent? e) { }

    public override void OnInterrupt() { }
}

/// <summary>Session-facing injector: forwards to the accessibility service when it is enabled.</summary>
internal sealed class AccessibilityInjectorProxy : IInputInjector
{
    public void OnTouch(TouchPayload touch) => BydAccessibilityService.Injector?.OnTouch(touch);
    public void OnKey(KeyPayload key) => BydAccessibilityService.Injector?.OnKey(key);
    public void OnText(TextPayload text) => BydAccessibilityService.Injector?.OnText(text);
}
