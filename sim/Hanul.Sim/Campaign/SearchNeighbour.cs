namespace Hanul.Sim.Campaign;

/// <summary>A town household member carrying the lantern, with no campaign character ID.</summary>
public readonly record struct SearchNeighbour(int Serial, int Look)
{
    // "SN" with the sign bit set, followed by a byte each for the household and sprite.
    // This fits the existing road and return records. -1 still means nobody.
    private const int Tag = unchecked((int)0xD34E0000);

    // TownView reserves nine named slots, then up to 35 households with ten atlas looks.
    // A smaller crowd on return can still seat someone from the original town.
    public int Key => Serial is >= 9 and <= 43 && Look is >= 0 and < 10 ? Tag | (Serial << 8) | Look : -1;

    public static bool TryRead(int key, out SearchNeighbour neighbour)
    {
        var decoded = new SearchNeighbour((key >> 8) & 0xff, key & 0xff);
        if (key != -1 && decoded.Key == key)
        {
            neighbour = decoded;
            return true;
        }
        neighbour = default;
        return false;
    }
}
