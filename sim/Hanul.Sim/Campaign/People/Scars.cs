namespace Hanul.Sim.Campaign.People;

/// <summary>
/// Lasting wounds a general carries out of a lost or bloody battle. Each costs an ability for good; a face scar also
/// makes a name. A person can carry several, and a body that has taken two hardens against the next.
/// </summary>
[Flags]
public enum Scar : byte
{
    None = 0,

    /// <summary>외눈: an eye lost to an arrow; valour falls.</summary>
    LostEye = 1,

    /// <summary>절름발이: a leg that never set right; valour falls hard.</summary>
    Lame = 2,

    /// <summary>잘린 손가락: fingers lost on the sword hand; valour and command fall.</summary>
    MaimedHand = 4,

    /// <summary>칼자국: a cut across the face; charm falls, but the story travels and fame grows.</summary>
    FaceScar = 8,
}

/// <summary>
/// Honours a general earns in the field or the lists, each once. Marks are what a long career leaves besides scars:
/// they raise an ability when earned and change how the next battle treats the bearer.
/// </summary>
[Flags]
public enum BattleMark : byte
{
    None = 0,

    /// <summary>백전노장: ten battles fought; command rises and defeats weigh less.</summary>
    Veteran = 1,

    /// <summary>상승장군: five victories running; valour rises and the name spreads.</summary>
    Unbeaten = 2,

    /// <summary>단련된 몸: two scars carried; wounds come half as often.</summary>
    Hardened = 4,

    /// <summary>대회 우승자: won a tournament; charm rises.</summary>
    Champion = 8,
}
