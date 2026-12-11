namespace Hanul.Sim.Campaign.People;

/// <summary>What a plot sets out to do.</summary>
public enum SchemeKind : byte
{
    /// <summary>암살: the target dies when it succeeds; the deed is a secret only the plotter knows.</summary>
    Murder,

    /// <summary>유혹: the two become lovers; a secret when either is married.</summary>
    Seduce,

    /// <summary>회유: the target warms to the plotter, and serves their court more gladly.</summary>
    Sway,

    /// <summary>명분 날조: forged records give the plotter a claim on a region another court holds.</summary>
    Fabricate,

    /// <summary>첩보망: agents in another court; the spymaster reads its secrets and plots against it go easier.</summary>
    Network,
}

/// <summary>What a secret would cost its owner if it came out.</summary>
public enum SecretKind : byte
{
    /// <summary>The owner had the other killed.</summary>
    Murder,

    /// <summary>The owner and the other are lovers behind a spouse's back.</summary>
    Lover,

    /// <summary>The owner's claim on a region rests on forged records (the region is the other).</summary>
    Forgery,

    /// <summary>The owner plotted against the other and was found out by them only.</summary>
    Plot,

    /// <summary>The owner, a governor, skimmed the treasury of the court (the other).</summary>
    Embezzlement,

    /// <summary>The owner sided with a faction that rose against the ruler (the other).</summary>
    Treason,

    /// <summary>숨은 신앙: keeps a hidden faith (Other is its faith index) at a court of another.</summary>
    HiddenFaith,
}

/// <summary>What the holder of a hook makes its target do.</summary>
public enum HookDemand : byte
{
    /// <summary>Stay loyal: loyalty rises and the target quits any faction.</summary>
    Loyalty,

    /// <summary>Pay: half the target's purse goes to the holder (the treasury, for a ruler).</summary>
    Silver,

    /// <summary>Serve: the target joins the holder's court.</summary>
    Service,
}

/// <summary>On what grounds a claim rests.</summary>
public enum ClaimKind : byte
{
    /// <summary>고토: land the court held and lost; the court remembers it for <c>AncestralClaimDays</c>.</summary>
    Ancestral,

    /// <summary>날조: forged by a scheme; held by a person and gone when the forgery comes out.</summary>
    Fabricated,

    /// <summary>계승권: a passed-over child or a deposed ruler's claim on a court's seat.</summary>
    Throne,

    /// <summary>성전: a court's holy war over a holy site of its faith, or over land that keeps its faith; held by the court.</summary>
    Holy,
}

/// <summary>What a faction inside a court wants from its ruler.</summary>
public enum CourtFactionKind : byte
{
    /// <summary>옹립파: put the claimant on the seat.</summary>
    Claimant,

    /// <summary>자립파: a lighter crown; the treasury shared out and the ruler's house humbled.</summary>
    Liberty,
}

/// <summary>Scars of a mind that broke under stress; a person can carry several.</summary>
[Flags]
public enum Affliction : byte
{
    None = 0,

    /// <summary>우울: charm falls and loyalty sinks.</summary>
    Melancholy = 1,

    /// <summary>의심병: charm falls, but plots against the person go hard.</summary>
    Paranoia = 2,

    /// <summary>폭음: governance and wisdom fall, but stress drains faster.</summary>
    Drink = 4,
}

/// <summary>The five roads a house can spend its renown on, each with three steps.</summary>
public enum LegacyTrack : byte
{
    /// <summary>무략: children come of age stronger in valour and command.</summary>
    Martial,

    /// <summary>책략: plots by the house go easier and plots against it harder.</summary>
    Intrigue,

    /// <summary>혈통: children come of age a little better at everything.</summary>
    Blood,

    /// <summary>치세: children come of age better at governing.</summary>
    Stewardship,

    /// <summary>인망: members stay loyal and shake off stress.</summary>
    Kinship,
}

/// <summary>A plot under way: who plots against whom, how far it has come and how much the plotter has had to hide.</summary>
public sealed class Scheme
{
    public Scheme(int id, SchemeKind kind, int owner, int target, int region, int startDay)
    {
        Id = id;
        Kind = kind;
        Owner = owner;
        Target = target;
        Region = region;
        StartDay = startDay;
    }

    public int Id { get; }

    public SchemeKind Kind { get; }

    /// <summary>The plotter.</summary>
    public int Owner { get; }

    /// <summary>The person plotted against, or the faction a network is spun in.</summary>
    public int Target { get; }

    /// <summary>The region a forged claim is for, or -1.</summary>
    public int Region { get; }

    public int StartDay { get; }

    /// <summary>0..100; at 100 the plot is sprung.</summary>
    public int Progress { get; set; }
}

/// <summary>Something a person did that others could use against them, and who knows of it.</summary>
public sealed class Secret
{
    public Secret(int id, SecretKind kind, int owner, int other, int day)
    {
        Id = id;
        Kind = kind;
        Owner = owner;
        Other = other;
        Day = day;
    }

    public int Id { get; }

    public SecretKind Kind { get; }

    public int Owner { get; }

    /// <summary>The person, region or faction the secret is about, by kind.</summary>
    public int Other { get; }

    public int Day { get; }

    /// <summary>People who know, in ascending id order; the owner always does.</summary>
    public List<int> KnownBy { get; } = new();

    public bool Knows(int person) => KnownBy.BinarySearch(person) >= 0;

    public void Learn(int person)
    {
        int at = KnownBy.BinarySearch(person);
        if (at < 0)
        {
            KnownBy.Insert(~at, person);
        }
    }
}

/// <summary>
/// A hold one person has over another: a weak hook is spent on its first use, a strong one (a murder, a plot against
/// the holder) can be used again a year later.
/// </summary>
public sealed class Hook
{
    public Hook(int holder, int target, bool strong, int secret, int since)
    {
        Holder = holder;
        Target = target;
        Strong = strong;
        Secret = secret;
        Since = since;
    }

    public int Holder { get; }

    public int Target { get; }

    public bool Strong { get; }

    /// <summary>The secret the hook rests on, or -1.</summary>
    public int Secret { get; }

    public int Since { get; }

    /// <summary>The first day the hook can be used again.</summary>
    public int ReadyDay { get; set; }
}

/// <summary>A right to a region or a seat that a court can go to war over.</summary>
public sealed class Claim
{
    public Claim(ClaimKind kind, int holder, int court, int region, int day)
    {
        Kind = kind;
        Holder = holder;
        Court = court;
        Region = region;
        Day = day;
    }

    public ClaimKind Kind { get; }

    /// <summary>The person who holds it, or -1 for a court's ancestral claim.</summary>
    public int Holder { get; }

    /// <summary>For an ancestral claim the court that remembers the land; for a throne claim the court whose seat it is; else -1.</summary>
    public int Court { get; }

    /// <summary>The region claimed, or -1 for a throne.</summary>
    public int Region { get; }

    public int Day { get; }
}

/// <summary>A war fought to press a claim: when the attacker takes the region, the war ends and the claim is won.</summary>
public readonly record struct ClaimWar(int Attacker, int Defender, int Region, int Claimant);

/// <summary>
/// A faction inside a court: discontented members banding together. As their strength against the loyal grows their
/// discontent rises, and at its height they put a demand to the ruler, who gives way or faces a revolt.
/// </summary>
public sealed class CourtFaction
{
    public CourtFaction(int id, CourtFactionKind kind, int court, int leader, int claimant, int formedDay)
    {
        Id = id;
        Kind = kind;
        Court = court;
        Leader = leader;
        Claimant = claimant;
        FormedDay = formedDay;
    }

    public int Id { get; }

    public CourtFactionKind Kind { get; }

    public int Court { get; }

    public int Leader { get; set; }

    /// <summary>The person a claimant faction would seat, or -1.</summary>
    public int Claimant { get; }

    public int FormedDay { get; }

    /// <summary>Members in ascending id order, the leader among them.</summary>
    public List<int> Members { get; } = new();

    /// <summary>0..100; at 100 the faction makes its demand.</summary>
    public int Discontent { get; set; }

    /// <summary>The day the demand was put to the ruler, or -1 before.</summary>
    public int DemandDay { get; set; } = -1;

    public bool Has(int person) => Members.BinarySearch(person) >= 0;
}

/// <summary>A court event waiting for the person it happened to (or their player) to choose what to do.</summary>
public sealed class PendingCourtEvent
{
    public PendingCourtEvent(int id, Hanul.Sim.Content.ContentId eventId, int subject, int other, int court, int day, int expiresDay)
    {
        Id = id;
        EventId = eventId;
        Subject = subject;
        Other = other;
        Court = court;
        Day = day;
        ExpiresDay = expiresDay;
    }

    public int Id { get; }

    public Hanul.Sim.Content.ContentId EventId { get; }

    public int Subject { get; }

    /// <summary>The other person the event involves, or -1.</summary>
    public int Other { get; }

    public int Court { get; }

    public int Day { get; }

    /// <summary>The original resting place a guide's follow-up is about.</summary>
    public RoadRestStop? RestStop { get; internal set; }

    /// <summary>Past this day the person's own nature decides.</summary>
    public int ExpiresDay { get; }
}
