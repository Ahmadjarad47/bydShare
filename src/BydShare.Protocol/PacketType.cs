namespace BydShare.Protocol;

public enum PacketType : byte
{
    Hello = 1,
    Config = 2,
    Video = 3,
    Audio = 4,
    Touch = 5,
    Key = 6,
    RequestKeyframe = 7,
    Ping = 8,
    Pong = 9,
    Bye = 10,
    LaunchApp = 11,
    AppList = 12,
    Text = 13,

    /// <summary>Phone to receiver: another receiver owns the session, so this connection is refused (no payload).</summary>
    Busy = 14,
}

[Flags]
public enum PacketFlags : byte
{
    None = 0,
    KeyFrame = 1,
    CodecConfig = 2,
}
