using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>How hard a court taxes its land: low taxes buy order, high taxes buy silver.</summary>
public enum TaxLevel
{
    Low,
    Normal,
    High,
}

/// <summary>Start raising a building in a held region; the silver is paid at once and the work takes the building's days.</summary>
public sealed record BuildCommand : SimCommand
{
    public required int Region { get; init; }

    public required ContentId Building { get; init; }
}

/// <summary>Stop the work in a region; half the silver comes back.</summary>
public sealed record CancelBuildCommand : SimCommand
{
    public required int Region { get; init; }
}

/// <summary>Pay to finish the work in a region by tomorrow: the days left cost silver, a great work thrice as dear.</summary>
public sealed record HurryBuildCommand : SimCommand
{
    public required int Region { get; init; }
}

/// <summary>Open the court's granaries to a region in hard times: its hardships end <see cref="CampaignWorld.ReliefDays"/> days sooner.</summary>
public sealed record ReliefCommand : SimCommand
{
    public required int Region { get; init; }
}

/// <summary>Tell a region what to put first; an empty focus lets it go its own way.</summary>
public sealed record SetFocusCommand : SimCommand
{
    public required int Region { get; init; }

    public ContentId? Focus { get; init; }
}

/// <summary>Set the doctrine the court's learning goes to; points already gathered carry over.</summary>
public sealed record ResearchCommand : SimCommand
{
    public required ContentId Doctrine { get; init; }
}

/// <summary>Proclaim an edict (<see cref="Enact"/>) or revoke one in force.</summary>
public sealed record EdictCommand : SimCommand
{
    public required ContentId Edict { get; init; }

    public required bool Enact { get; init; }
}

/// <summary>Set the court's tax level.</summary>
public sealed record TaxCommand : SimCommand
{
    public required TaxLevel Level { get; init; }
}

/// <summary>Answer an affair before the court (나랏일) with one of its options.</summary>
public sealed record AnswerAffairCommand : SimCommand
{
    public required int AffairId { get; init; }

    public required int Option { get; init; }
}

/// <summary>Raise a new army in a held region from its recruits, paying for the men's arms; the blocks fill up later at home.</summary>
public sealed record RaiseArmyCommand : SimCommand
{
    public required int Region { get; init; }
}

/// <summary>Seat a court member in a council seat, or empty the seat with a negative character id.</summary>
public sealed record AppointMinisterCommand : SimCommand
{
    public required ContentId Seat { get; init; }

    public required int CharacterId { get; init; }
}

/// <summary>Set the duty a council seat's minister works on, by the duty's key.</summary>
public sealed record SetDutyCommand : SimCommand
{
    public required ContentId Seat { get; init; }

    public required string Duty { get; init; }
}

/// <summary>Begin reforming one law group toward the next rung, paying its authority; an empty law abandons the reform under way.</summary>
public sealed record ReformCommand : SimCommand
{
    public ContentId? Law { get; init; }
}

/// <summary>The court holds a great rite (대제례): silver for piety and the clergy's favour, once in a while.</summary>
public sealed record HoldRiteCommand : SimCommand;

/// <summary>The ruler (or the issuing hero, standing at the site) goes on pilgrimage to a holy site of their faith.</summary>
public sealed record PilgrimageCommand : SimCommand
{
    public required ContentId Site { get; init; }
}

/// <summary>The court spends piety to call a holy war (성전) over a region: a holy site of its faith, or land that keeps it.</summary>
public sealed record HolyWarCommand : SimCommand
{
    public required ContentId Region { get; init; }
}

/// <summary>The excommunicated ruler pays piety and silver to be taken back into the faith.</summary>
public sealed record AtoneCommand : SimCommand;

/// <summary>The ruler takes up another faith (개종), paying piety by how far it stands from their own.</summary>
public sealed record AdoptFaithCommand : SimCommand
{
    public required ContentId Faith { get; init; }
}

/// <summary>The ruler spends renown to take up a tradition (전통) into the court's culture, in a free slot of its age.</summary>
public sealed record AdoptTraditionCommand : SimCommand
{
    public required ContentId Tradition { get; init; }
}

/// <summary>The court lets a tradition go, freeing its slot.</summary>
public sealed record DropTraditionCommand : SimCommand
{
    public required ContentId Tradition { get; init; }
}
