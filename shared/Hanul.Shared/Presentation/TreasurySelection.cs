using System;
using System.Collections.Generic;
using Hanul.Sim.Campaign.People;

namespace Hanul.Shared.Presentation;

/// <summary>Keep treasure selection attached to an item instance, not its changing renown rank.</summary>
public static class TreasurySelection
{
    public static int Find(IReadOnlyList<Item> pieces, int selectedId)
    {
        if (selectedId < 0)
        {
            return -1;
        }

        for (int i = 0; i < pieces.Count; i++)
        {
            if (pieces[i].Id == selectedId)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Find the exact workshop maker, including the hired master (-1).</summary>
    public static int FindArtisan(IReadOnlyList<int> artisans, int selectedId)
    {
        for (int i = 0; i < artisans.Count; i++)
        {
            if (artisans[i] == selectedId)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Cycle the live roster by identity; a missing selection starts at the first option.</summary>
    public static int NextArtisan(IReadOnlyList<int> artisans, int selectedId)
    {
        if (artisans.Count == 0)
        {
            return -1;
        }

        int index = FindArtisan(artisans, selectedId);
        return artisans[(index + 1) % artisans.Count];
    }

    // Only drawing/navigation may fall back to a nearby row. Actions must use Find instead.
    public static int Resolve(IReadOnlyList<Item> pieces, int selectedId, int oldIndex)
    {
        int index = Find(pieces, selectedId);
        return index >= 0 ? index : pieces.Count == 0 ? -1 : Math.Clamp(oldIndex, 0, pieces.Count - 1);
    }
}
