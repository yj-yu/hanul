namespace Hanul.Shared.Protocol;

/// <summary>
/// Wire protocol version. Client and server refuse to talk when the major differs; a minor bump adds
/// optional messages only. Bump <see cref="Major"/> whenever a message layout changes incompatibly.
/// </summary>
public static class ProtocolVersion
{
    public const int Major = 0;
    public const int Minor = 1;

    public static string Current => $"{Major}.{Minor}";

    public static bool IsCompatible(int otherMajor) => otherMajor == Major;
}
