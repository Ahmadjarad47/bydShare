using System.Diagnostics;
using Android.AccessibilityServices;
using Android.Graphics;
using Android.OS;
using BydShare.Core;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>
/// IInputInjector that replays touches with dispatchGesture. The stroke planning lives in
/// <see cref="GestureBuilder"/>; this class only builds GestureDescriptions and keeps one gesture in flight.
/// </summary>
public sealed class AccessibilityInputInjector : IInputInjector
{
    private const int LongPressCheckDelayMs = 520;

    private readonly AccessibilityService _service;
    private readonly GestureBuilder _builder = new();
    private readonly Handler _handler = new(Looper.MainLooper!);
    private readonly Dictionary<int, GestureDescription.StrokeDescription> _strokes = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _lock = new();
    private bool _inFlight;

    internal AccessibilityInputInjector(AccessibilityService service) => _service = service;

    private long NowMs => _clock.ElapsedMilliseconds;

    public void OnTouch(TouchPayload touch)
    {
        lock (_lock)
        {
            if (touch.Action == TouchAction.Down && !_builder.HasPointers)
            {
                var screen = ScreenMetrics.Get(_service);
                _builder.SetScreen(screen.Width, screen.Height);
            }
            _builder.OnTouch(touch, NowMs);
            TryDispatch();
        }

        if (touch.Action == TouchAction.Down)
            _handler.PostDelayed(() => { lock (_lock) TryDispatch(); }, LongPressCheckDelayMs); // long-press detection
    }

    public void OnKey(KeyPayload key)
    {
        var action = key.Key switch
        {
            KeyCode.Back => GlobalAction.Back,
            KeyCode.Home => GlobalAction.Home,
            KeyCode.Recents => GlobalAction.Recents,
            _ => (GlobalAction?)null,
        };
        if (action is { } a) _service.PerformGlobalAction(a);
    }

    /// <summary>Appends text to the focused editable field (ACTION_SET_TEXT).</summary>
    public void OnText(TextPayload text)
    {
        var node = _service.RootInActiveWindow?.FindFocus(Android.Views.Accessibility.NodeFocus.Input);
        if (node == null || !node.Editable)
        {
            BydLog.W("No focused editable field for text input");
            return;
        }

        bool hint = OperatingSystem.IsAndroidVersionAtLeast(26) && node.ShowingHintText;
        var combined = TextEditing.Append(node.Text?.ToString(), hint, text.Text);
        using var args = new Bundle();
        args.PutCharSequence(Android.Views.Accessibility.AccessibilityNodeInfo.ActionArgumentSetTextCharsequence, combined);
        node.PerformAction(Android.Views.Accessibility.Action.SetText, args);
    }

    private void TryDispatch()
    {
        if (_inFlight) return;
        var command = _builder.Next(NowMs);
        if (command == null) return;

        try
        {
            var gesture = Build(command);
            _inFlight = true;
            if (_service.DispatchGesture(gesture, new ResultCallback(this), _handler)) return;
            _inFlight = false;
            ResetState();
        }
        catch (Exception ex)
        {
            // e.g. a stroke the system rejects: never leave the injector stuck "in flight"
            BydLog.W($"Gesture dispatch failed: {ex.Message}");
            _inFlight = false;
            ResetState();
        }
    }

    private GestureDescription Build(GestureCommand command)
    {
        var screen = ScreenMetrics.Get(_service);
        var builder = new GestureDescription.Builder();
        foreach (var s in command.Segments)
        {
            using var path = new Android.Graphics.Path();
            float fx = Math.Clamp(s.FromX, 0, screen.Width - 1), fy = Math.Clamp(s.FromY, 0, screen.Height - 1);
            float tx = Math.Clamp(s.ToX, 0, screen.Width - 1), ty = Math.Clamp(s.ToY, 0, screen.Height - 1);
            path.MoveTo(fx, fy);
            if (fx != tx || fy != ty) path.LineTo(tx, ty);

            GestureDescription.StrokeDescription? stroke = s.ContinuesPrevious && _strokes.TryGetValue(s.PointerId, out var previous)
                ? previous.ContinueStroke(path, 0, s.DurationMs, s.WillContinue)
                : new GestureDescription.StrokeDescription(path, 0, s.DurationMs, s.WillContinue);
            if (stroke == null) continue;

            if (s.WillContinue) _strokes[s.PointerId] = stroke;
            else _strokes.Remove(s.PointerId);
            builder.AddStroke(stroke);
        }
        return builder.Build()!;
    }

    private void ResetState()
    {
        _builder.Reset();
        _strokes.Clear();
    }

    private void OnGestureFinished(bool completed)
    {
        lock (_lock)
        {
            _inFlight = false;
            if (!completed) { ResetState(); return; }
            TryDispatch();
        }
    }

    private sealed class ResultCallback(AccessibilityInputInjector owner) : AccessibilityService.GestureResultCallback
    {
        public override void OnCompleted(GestureDescription? gestureDescription) => owner.OnGestureFinished(true);

        public override void OnCancelled(GestureDescription? gestureDescription) => owner.OnGestureFinished(false);
    }
}
