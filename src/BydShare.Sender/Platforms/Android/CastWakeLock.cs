using Android.Content;
using Android.OS;
using BydShare.Core;

namespace BydShare.Sender.Cast;

/// <summary>Partial wake lock held only while a receiver streams, and only when the battery policy allows.</summary>
internal sealed class CastWakeLock : IDisposable
{
    private readonly Context _context;
    private PowerManager.WakeLock? _lock;

    public CastWakeLock(Context context) => _context = context;

    public void Update(bool streaming)
    {
        bool hold = WakePolicy.ShouldHold(AppSettings.KeepAwake, streaming, BatteryPercent(out var charging), charging);
        if (hold && _lock == null)
        {
            var pm = (PowerManager)_context.GetSystemService(Context.PowerService)!;
            _lock = pm.NewWakeLock(WakeLockFlags.Partial, "BydShare:cast");
            _lock?.Acquire();
        }
        else if (!hold) Release();
    }

    private int BatteryPercent(out bool charging)
    {
        charging = false;
        using var filter = new IntentFilter(Intent.ActionBatteryChanged);
        var status = _context.RegisterReceiver(null, filter);
        if (status == null) return -1;

        int level = status.GetIntExtra(BatteryManager.ExtraLevel, -1);
        int scale = status.GetIntExtra(BatteryManager.ExtraScale, -1);
        var state = (BatteryStatus)status.GetIntExtra(BatteryManager.ExtraStatus, -1);
        charging = state is BatteryStatus.Charging or BatteryStatus.Full;
        return level < 0 || scale <= 0 ? -1 : level * 100 / scale;
    }

    private void Release()
    {
        var l = _lock;
        _lock = null;
        try { if (l?.IsHeld == true) l.Release(); }
        catch (Exception ex) { BydLog.W($"Wake lock release failed: {ex.Message}"); }
    }

    public void Dispose() => Release();
}
