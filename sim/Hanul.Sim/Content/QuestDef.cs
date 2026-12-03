namespace Hanul.Sim.Content;

/// <summary>What kind of errand of the road a quest is; each becomes a <see cref="Hanul.Sim.Campaign.People.MissionKind"/> when posted.</summary>
public enum QuestKind : byte
{
    /// <summary>Carry something to one of the court's regions.</summary>
    Courier,

    /// <summary>Bring a party to one of the court's regions at the head of enough men.</summary>
    Escort,

    /// <summary>Bring a person of the road to the court's seat as a companion.</summary>
    Introduce,
}

/// <summary>
/// An errand of the road a court posts from content: a letter to carry, a party to escort, a person to bring to court.
/// Data only; the campaign finds a destination or a person for it, posts it as a mission open to anyone passing the
/// board and judges it like any other errand.
/// </summary>
public sealed record QuestDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>What the court asks, with {court}, {region} and {target} standing for the court, the destination (an introduction's seat) and the person sought.</summary>
    public required LocalizedText Text { get; init; }

    public QuestKind Kind { get; init; } = QuestKind.Courier;

    public int Weight { get; init; } = 10;

    /// <summary>Days the errand stands.</summary>
    public int Days { get; init; } = 20;

    /// <summary>Men the taker must lead to carry it (an escort); 0 for an errand a lone rider can run.</summary>
    public int NeedsMen { get; init; }

    public int RewardSilver { get; init; } = 20;

    public int RewardFame { get; init; } = 3;

    /// <summary>Merit toward the court's ranks, for a taker sworn to the court.</summary>
    public int Merit { get; init; } = 5;

    /// <summary>For an introduction: the court wants someone with at least this much of the ability it is after (or of their best, when none is named).</summary>
    public int MinAbility { get; init; } = 40;

    /// <summary>For an introduction: valour, wisdom, command, governance or charm; any when omitted.</summary>
    public string? Ability { get; init; }

    /// <summary>Quests the court may post next, offered to whoever carried this one, each rolled in order when it is done.</summary>
    public IReadOnlyList<QuestFollowUp> FollowUps { get; init; } = Array.Empty<QuestFollowUp>();

    /// <summary>Posted only as a follow-up to another quest, never on its own.</summary>
    public bool SequelOnly { get; init; }

    /// <summary>Only courts of this culture post it; any court when omitted.</summary>
    public ContentId? Culture { get; init; }

    /// <summary>An item forged for whoever carries the quest out: the prize at the end of a legendary chain. A unique one already in the world is paid out in silver instead.</summary>
    public ContentId? RewardItem { get; init; }

    /// <summary>Records a played hero receives upon delivering the quest.</summary>
    public IReadOnlyList<ContentId> RewardLore { get; init; } = Array.Empty<ContentId>();

    /// <summary>A story quest: posted only when a beat of the saga names it, never drawn for the board.</summary>
    public bool Story { get; init; }

    /// <summary>A story courier may deliver to another court's region.</summary>
    public bool ForeignDestination { get; init; }

    /// <summary>The issuing court waives its toll on the courier's final approach to a destination it still holds.</summary>
    public bool DestinationTollWrit { get; init; }

    /// <summary>Evidence of a toll writ withdrawn because its issuer lost the receiving town.</summary>
    public ContentId? DestinationLostLore { get; init; }
}

/// <summary>A quest that may follow another, with the odds in a hundred that the court posts it.</summary>
public sealed record QuestFollowUp
{
    public required ContentId Quest { get; init; }

    public int Odds { get; init; } = 100;
}
