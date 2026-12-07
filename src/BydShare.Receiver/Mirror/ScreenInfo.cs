using Android.Content;
using Android.Util;
using Android.Runtime;
using Android.Views;

namespace BydShare.Receiver.Mirror;

public readonly record struct ScreenInfo(int Width, int Height, int DensityDpi)
{
    /// <summary>Real display size (landscape orientation) plus density.</summary>
    public static ScreenInfo Get(Context context)
    {
        var wm = context.GetSystemService(Context.WindowService)!.JavaCast<IWindowManager>();
        var metrics = new DisplayMetrics();
#pragma warning disable CA1422 // GetRealMetrics: simplest rotation-aware size across API 24+
        wm.DefaultDisplay!.GetRealMetrics(metrics);
#pragma warning restore CA1422
        int w = metrics.WidthPixels, h = metrics.HeightPixels;
        return new ScreenInfo(Math.Max(w, h), Math.Min(w, h), (int)metrics.DensityDpi);
    }
}
