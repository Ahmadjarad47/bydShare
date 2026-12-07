namespace BydShare.Protocol;

public static class ProtocolConstants
{
    public const int DefaultPort = 27183;
    public const string NsdServiceType = "_bydshare._tcp";
    public const int ProtocolVersion = 1;
    public const int HeaderSize = 14;
    public const int MaxPayloadSize = 8 * 1024 * 1024;
}
