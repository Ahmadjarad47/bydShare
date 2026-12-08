using Android.Media.Projection;

namespace BydShare.Sender.Cast;

/// <summary>The live screen-capture objects shared with client sessions (held in an AsyncGate).</summary>
internal sealed record ProjectionContext(MediaProjection Projection, VirtualDisplayHost Display);
