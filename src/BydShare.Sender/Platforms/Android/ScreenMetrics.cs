using Android.Content;
using Android.Hardware.Display;
using Android.Util;
using Android.Views;

namespace BydShare.Sender.Cast;

/// <param name="Rotation">Display rotation in degrees (0, 90, 180, 270).</param>
internal readonly record struct ScreenSize(int Width, int Height, int DensityDpi, int Rotation = 0);

internal static class ScreenMetrics
{
    /// <summary>Real (physical) size of the default display in its current rotation.</summary>
    public static ScreenSize Get(Context context)
    {
        var dm = (DisplayManager)context.GetSystemService(Context.DisplayService)!;
        var display = dm.GetDisplay(Display.DefaultDisplay)!;
        var metrics = new DisplayMetrics();
#pragma warning disable CA1422 // GetRealMetrics: still the only rotation-aware API usable from a Service context
        display.GetRealMetrics(metrics);
#pragma warning restore CA1422
        return new ScreenSize(metrics.WidthPixels, metrics.HeightPixels, (int)metrics.DensityDpi, (int)display.Rotation * 90);
    }
}
