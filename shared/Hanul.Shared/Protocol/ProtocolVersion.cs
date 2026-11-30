namespace Hanul.Shared.Protocol;

/// <summary>
/// Wire protocol version. Client and server refuse to talk when the major differs; a minor bump adds
/// optional messages only. Bump <see cref="Major"/> whenever a message layout changes incompatibly.
/// </summary>
public static class ProtocolVersion
{
    public const int Major = 12;
    public const int Minor = 0;

    public static string Current => $"{Major}.{Minor}";

    /// <summary>Transport-level key both ends must present; keeps stray UDP traffic off the port.</summary>
    public static string ConnectionKey => $"hanul/{Major}";

    public static bool IsCompatible(int otherMajor) => otherMajor == Major;
}
