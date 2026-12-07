using Android.Content;
using Android.Graphics;
using Android.Views;
using Microsoft.Maui.Handlers;

namespace BydShare.Receiver.Controls;

public class VideoSurfaceHandler : ViewHandler<VideoSurface, SurfaceView>
{
    public static readonly IPropertyMapper<VideoSurface, VideoSurfaceHandler> Mapper =
        new PropertyMapper<VideoSurface, VideoSurfaceHandler>(ViewMapper);

    private HolderCallback? _callback;

    public VideoSurfaceHandler() : base(Mapper) { }

    protected override SurfaceView CreatePlatformView()
    {
        var view = new SurfaceView(Context);
        view.Holder?.SetFormat(Format.Opaque);
        return view;
    }

    protected override void ConnectHandler(SurfaceView platformView)
    {
        base.ConnectHandler(platformView);
        _callback = new HolderCallback(VirtualView);
        platformView.Holder?.AddCallback(_callback);
        if (platformView.Holder?.Surface is { IsValid: true } existing)
            VirtualView.SetSurface(existing);
    }

    protected override void DisconnectHandler(SurfaceView platformView)
    {
        if (_callback != null) platformView.Holder?.RemoveCallback(_callback);
        _callback?.Dispose();
        _callback = null;
        VirtualView.SetSurface(null);
        base.DisconnectHandler(platformView);
    }

    private sealed class HolderCallback(VideoSurface view) : Java.Lang.Object, ISurfaceHolderCallback
    {
        public void SurfaceCreated(ISurfaceHolder holder) => view.SetSurface(holder.Surface);

        public void SurfaceChanged(ISurfaceHolder holder, Format format, int width, int height)
        {
            // Same Surface object but possibly re-created internally; republish only if we had lost it.
            if (view.Surface == null && holder.Surface is { IsValid: true } s) view.SetSurface(s);
        }

        public void SurfaceDestroyed(ISurfaceHolder holder) => view.SetSurface(null);
    }
}
