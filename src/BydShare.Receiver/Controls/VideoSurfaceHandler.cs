using Android.Graphics;
using Android.Views;
using BydShare.Core;
using BydShare.Protocol;
using Microsoft.Maui.Handlers;

namespace BydShare.Receiver.Controls;

public class VideoSurfaceHandler : ViewHandler<VideoSurface, SurfaceView>
{
    private const long MoveIntervalUs = 8_333; // ~120 Hz

    public static readonly IPropertyMapper<VideoSurface, VideoSurfaceHandler> Mapper =
        new PropertyMapper<VideoSurface, VideoSurfaceHandler>(ViewMapper);

    private readonly MoveThrottle _moveThrottle = new(MoveIntervalUs);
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
        platformView.Touch += OnTouch;
    }

    protected override void DisconnectHandler(SurfaceView platformView)
    {
        platformView.Touch -= OnTouch;
        if (_callback != null) platformView.Holder?.RemoveCallback(_callback);
        _callback?.Dispose();
        _callback = null;
        VirtualView.SetSurface(null);
        base.DisconnectHandler(platformView);
    }

    private void OnTouch(object? sender, Android.Views.View.TouchEventArgs e)
    {
        e.Handled = true; // consume so we keep receiving the whole gesture
        if (e.Event is not { } ev || sender is not Android.Views.View view) return;

        float w = view.Width, h = view.Height;
        int index = ev.ActionIndex;
        switch (ev.ActionMasked)
        {
            case MotionEventActions.Down:
                _moveThrottle.Reset();
                Raise(TouchAction.Down, ev, index, w, h);
                break;
            case MotionEventActions.PointerDown:
                Raise(TouchAction.Down, ev, index, w, h);
                break;
            case MotionEventActions.Move:
                if (!_moveThrottle.Allow(ev.EventTime * 1000)) break;
                for (int i = 0; i < ev.PointerCount; i++) Raise(TouchAction.Move, ev, i, w, h);
                break;
            case MotionEventActions.PointerUp:
            case MotionEventActions.Up:
                Raise(TouchAction.Up, ev, index, w, h);
                break;
            case MotionEventActions.Cancel:
                VirtualView.RaiseTouch(new RawTouch(TouchAction.Cancel, 0, 0, 0, w, h));
                break;
        }
    }

    private void Raise(TouchAction action, MotionEvent ev, int index, float w, float h) =>
        VirtualView.RaiseTouch(new RawTouch(action, ev.GetPointerId(index), ev.GetX(index), ev.GetY(index), w, h));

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
