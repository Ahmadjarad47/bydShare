using Android.Content;
using Android.Hardware.Display;
using Android.Util;
using Android.Views;

namespace BydShare.Sender.Cast;

internal readonly record struct ScreenSize(int Width, int Height, int DensityDpi);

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
        return new ScreenSize(metrics.WidthPixels, metrics.HeightPixels, (int)metrics.DensityDpi);
    }
}
