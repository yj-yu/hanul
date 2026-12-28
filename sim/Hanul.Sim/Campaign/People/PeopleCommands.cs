using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>
/// Offer a drifter a place at court. The drifter must stand in a region the player holds or where one of the player's
/// armies rests; the treasury pays the asking price only when the drifter accepts, and a refusal closes the door for ten days.
/// </summary>
public sealed record RecruitCharacterCommand : SimCommand
{
    public required int CharacterId { get; init; }
}

/// <summary>
/// Give one of the player's people a post: <see cref="CharacterPost.General"/> of the army <see cref="Target"/>,
/// <see cref="CharacterPost.Governor"/> of the region <see cref="Target"/>, or <see cref="CharacterPost.Courtier"/> to
/// relieve them of whatever they hold. The ruler may lead an army but never governs a region.
/// </summary>
public sealed record AppointCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required CharacterPost Post { get; init; }

    public int Target { get; init; } = -1;
}

/// <summary>
/// Propose a marriage between two grown people, at least one of them the player's; the other may be a drifter, who
/// joins the court on acceptance. Both charms and how the two feel about each other decide the answer.
/// </summary>
public sealed record ProposeMarriageCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required int SpouseId { get; init; }
}

/// <summary>Give a child of the court a tutor in one ability; their yearly growth leans that way until they come of age.</summary>
public sealed record EducateCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required Ability Focus { get; init; }
}

public enum PrisonerFate : byte
{
    /// <summary>Set free: the prisoner walks out a drifter and remembers the kindness.</summary>
    Release,

    /// <summary>Offer a place at court; loyal men refuse, and a refusal keeps them in the cell.</summary>
    Recruit,

    /// <summary>Offer the prisoner back to their court for silver; the court answers within days.</summary>
    Ransom,

    /// <summary>Put to death; the kind-hearted at court lose faith unless the ruler is known to be cruel.</summary>
    Execute,
}

/// <summary>Decide what becomes of a prisoner the player holds.</summary>
public sealed record PrisonerCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required PrisonerFate Fate { get; init; }
}

/// <summary>
/// The ruler names one of their blood or house heir to the seat. Under the law of designation the heir inherits;
/// under the other laws the name weighs in the choice.
/// </summary>
public sealed record NameHeirCommand : SimCommand
{
    public required int CharacterId { get; init; }
}

/// <summary>The ruler (the player's faction) hands one of their own items to a grown person of the court.</summary>
public sealed record GiveItemCommand : SimCommand
{
    public required int ItemId { get; init; }

    public required int CharacterId { get; init; }
}

/// <summary>A person of the player's faction wears or puts away one of their items.</summary>
public sealed record EquipItemCommand : SimCommand
{
    public required int ItemId { get; init; }

    public required bool Equip { get; init; }
}

/// <summary>Hires a people's mercenary band into an army resting where that people lives; silver and standing decide the price.</summary>
public sealed record HireBandCommand : SimCommand
{
    public int ArmyId { get; init; }

    /// <summary>The people whose band is hired.</summary>
    public ContentId People { get; init; }

    /// <summary>Index into the people's band list.</summary>
    public int Band { get; init; }
}

/// <summary>Sends a mercenary block away from an army; the people take it as a slight.</summary>
public sealed record DismissBandCommand : SimCommand
{
    public int ArmyId { get; init; }

    /// <summary>Index of the block in the army's squads.</summary>
    public int Squad { get; init; }
}

/// <summary>
/// A person claims a character as the one they play. From then on the character is a hero: courts cannot hire or marry
/// them away, they never walk out on a lord of their own accord, and they command whatever army they lead. The
/// player id must be <see cref="CampaignWorld.HeroPlayerBase"/> plus the character id.
/// </summary>
public sealed record ClaimHeroCommand : SimCommand
{
    /// <summary>Whether the hero lives the daily life: hunger, weariness, meals and beds (a played hero; AI captains feel none of it).</summary>
    public bool Needs { get; init; }

    public required int CharacterId { get; init; }
}

/// <summary>
/// A hero raises a band, or grows the one they lead, with men of the land's culture waiting in the region they stand
/// in; each man costs a share of his unit's raising price from the hero's own purse.
/// </summary>
public sealed record RaiseBandCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required ContentId Unit { get; init; }

    public required int Count { get; init; }
}

/// <summary>
/// A captain offers their band to a court at war whose land they stand in: the court pays a daily wage for thirty days
/// and the band fights its enemies. With <see cref="Faction"/> -1 the captain walks away from the contract they hold.
/// </summary>
public sealed record ContractCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required int Faction { get; init; }
}

/// <summary>A hero on the road swears to a court whose land they stand in; a captain brings their band, which becomes the court's army under them.</summary>
public sealed record EnterServiceCommand : SimCommand
{
    public required int Faction { get; init; }
}

/// <summary>A hero in a court's service leaves it for the road; the court keeps the men they led.</summary>
public sealed record LeaveServiceCommand : SimCommand
{
}

/// <summary>
/// A person takes an open errand of a court: a court orders one of its own generals (player id the faction), or a hero
/// takes one for themselves (player id the hero's) as a general of the court or a captain under its contract.
/// </summary>
public sealed record TakeMissionCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required int MissionId { get; init; }
}

/// <summary>Gives an errand up; it counts as failed, though the court is a little less sour about a frank refusal than about a lapse.</summary>
public sealed record AbandonMissionCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required int MissionId { get; init; }
}

/// <summary>
/// A court (player id the faction) grants one of its regions in fief to a member of rank <see cref="Character.FiefRank"/>
/// or higher who holds none. The holder draws a quarter of the region's income and keeps the title until the land is lost,
/// they leave the court or they die, when it passes to kin who serve the same court.
/// </summary>
public sealed record GrantFiefCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required int Region { get; init; }
}

/// <summary>
/// A hero takes to the hills (player id the hero's): a drifter gathers an outlaw band where they stand, a captain turns
/// the band they lead outlaw. Every court remembers it.
/// </summary>
public sealed record TurnOutlawCommand : SimCommand
{
}

/// <summary>
/// A hero asks for someone's hand themselves (player id the hero's), where the two stand, with a gift of silver that
/// sweetens the answer and is paid only when it is yes. The spouse follows the hero into their court or onto the road.
/// </summary>
public sealed record HeroProposeCommand : SimCommand
{
    public required int SpouseId { get; init; }

    public int Gift { get; init; }
}

/// <summary>
/// A hero asks a drifter standing where they stand to ride with them as a companion: paid a joining gift on a yes and a
/// daily wage from the hero's purse after, sharing the hero's road and battles. A refusal closes the door for ten days.
/// </summary>
public sealed record HireCompanionCommand : SimCommand
{
    public required int CharacterId { get; init; }
}

/// <summary>A hero pays the quoted personal share to bring back a companion taken in their defeat.</summary>
public sealed record RedeemCompanionCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required int Captor { get; init; }

    public required int Price { get; init; }
}

/// <summary>A captured hero accepts a surviving companion's offer to pay the court and ride together again.</summary>
public sealed record AcceptCompanionRescueCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required int Captor { get; init; }

    public required int Price { get; init; }
}

/// <summary>A hero sends one of their companions away; they stay behind on the road where the company stands.</summary>
public sealed record DismissCompanionCommand : SimCommand
{
    public required int CharacterId { get; init; }
}

/// <summary>
/// A hero of the road who leads no band rides to a neighbouring region on their own (player id the hero's). A lone rider
/// is quicker than a column but goes a link at a time, the company rides along, and naming the region they stand in
/// turns them back.
/// </summary>
public sealed record TravelCommand : SimCommand
{
    public required int Region { get; init; }
    public bool CliffPath { get; init; }
    public ReliefEscortDeparture? ReliefEscort { get; init; }
    public BanditHuntOffer? BanditHunt { get; init; }
    public FoxRoadOffer? FoxRoad { get; init; }
    public GateTraveller? Fellow { get; init; }
    public bool MarketGuide { get; init; }
    /// <summary>The closed seasonal road read at the sign before taking this land detour.</summary>
    public int MarkedCrossing { get; init; } = -1;

    /// <summary>The hero has agreed to give up the course before riding out.</summary>
    public bool AbandonTraining { get; init; }
}

/// <summary>
/// A hero swears kinship (의형제) with one of their companions (player id the hero's): sworn kin draw no wage, never walk
/// out over a grudge and lend the hero their blade on top of their role.
/// </summary>
public sealed record SwearKinshipCommand : SimCommand
{
    public required int CharacterId { get; init; }
}

/// <summary>
/// The hero takes the next step at a site they have found where they stand: visits a shrine or spring, enters a delve,
/// presses on to the next room, or (with <see cref="Press"/> false) walks out of the delve with the haul.
/// </summary>
public sealed record ExploreSiteCommand : SimCommand
{
    public required int Site { get; init; }

    public bool Press { get; init; } = true;

    public bool Survey { get; init; }

    public bool Detour { get; init; }
}

/// <summary>The hero spends some hours at the shelves of a town house (a library, temple, school, shop ...) and reads, or buys, a book kept there.</summary>
public sealed record BrowseBooksCommand : SimCommand
{
    public required ContentId Structure { get; init; }
}

/// <summary>The hero spends some hours combing the region they stand in for hidden places, and may hear of others nearby.</summary>
public sealed record SearchRegionCommand : SimCommand;

/// <summary>The hero hires a local guide for some days: open country goes quicker, hidden places show, and the guide knows the land around.</summary>
public sealed record HireGuideCommand : SimCommand;

/// <summary>The hero buys a chart or guidebook from the map-seller of the town they stand in.</summary>
public sealed record BuyChartCommand : SimCommand
{
    public required ContentId Chart { get; init; }
}

/// <summary>The hero sets a mark with a short note on a region of their map, or clears it with <see cref="MapMark.None"/>.</summary>
public sealed record MarkMapCommand : SimCommand
{
    public required int Region { get; init; }

    public required MapMark Mark { get; init; }

    public string? Note { get; init; }
}

/// <summary>A hero swears an oath from content aloud (player id the hero's); one oath at a time.</summary>
public sealed record SwearOathCommand : SimCommand
{
    public required ContentId Oath { get; init; }
}

/// <summary>The played hero hunts the monster in the region where they stand, with their companions.</summary>
public sealed record HuntMonsterCommand : SimCommand
{
    public int? Target { get; init; }
    public bool Bait { get; init; }
}

/// <summary>The played hero answers the story a companion told them: help (paying its cost and taking its test) or turn away.</summary>
public sealed record AnswerStoryCommand : SimCommand
{
    public bool Help { get; init; }
}

/// <summary>
/// A hero (or a court, for its ruler) pays to have a legend of this kind told about themselves, starting where they
/// stand; the hero pays from their purse, a court from its treasury.
/// </summary>
public sealed record TellLegendCommand : SimCommand
{
    public required Hanul.Sim.Content.ContentId Legend { get; init; }
}

/// <summary>The played hero sits down at the card table where they stand and plays the day's player with a tactic.</summary>
public sealed record PlayCardsCommand : SimCommand
{
    public Hanul.Sim.Content.CardTactic Tactic { get; init; }

    /// <summary>Stake a treasure-map piece instead of silver: a win takes the player's piece, a loss gives one up.</summary>
    public bool StakePiece { get; init; }
}

/// <summary>The played hero buys a grown horse at the fair where they stand: of the line Breed (an index into the lines), or with -1 the best they can afford.</summary>
public sealed record BuyHorseCommand : SimCommand
{
    public int Breed { get; init; } = -1;

    /// <summary>True for a mare, false for a stallion.</summary>
    public bool Mare { get; init; }
}

/// <summary>The played hero stakes silver on local runner Runner (an index into the field) of the next race at the court seat where they stand.</summary>
public sealed record BetOnRaceCommand : SimCommand
{
    public int Runner { get; init; }

    public int Stake { get; init; }
}

/// <summary>The played hero recites a poem on theme Poem (an index into the themes) at the poetry gathering of the court where they stand.</summary>
public sealed record ComposePoemCommand : SimCommand
{
    public int Poem { get; init; }
}

/// <summary>The played hero holds memorial rite Rite (an index into the rites) on the haunted field they stand on.</summary>
public sealed record MournFieldCommand : SimCommand
{
    public int Rite { get; init; }
    public int ExpectedRegion { get; init; } = -1;
    public bool OwnArmyOnly { get; init; }
}

/// <summary>The played hero pays their respects at an inherited memorial.</summary>
public sealed record HonorMemorialCommand : SimCommand
{
    public int Site { get; init; }
    public bool Prayer { get; init; }
    public bool Tend { get; init; }
}

/// <summary>The played hero does good turn Kindness (an index into the good turns) for the town they stand in.</summary>
public sealed record DoKindnessCommand : SimCommand
{
    public int Kindness { get; init; }
}

/// <summary>The played hero, leading an army in a grateful town while their court is at war, calls its people to arms.</summary>
public sealed record CallVolunteersCommand : SimCommand
{
}

/// <summary>The played hero shares the spoils of the army they lead by custom Revel (an index into the customs).</summary>
public sealed record ShareSpoilsCommand : SimCommand
{
    public int Revel { get; init; }
    public SpoilsShareQuote? Expected { get; init; }
}

/// <summary>The played hero, leading an army while their court is at war, reads war proclamation Proclamation (an index into the proclamations).</summary>
public sealed record ProclaimCommand : SimCommand
{
    public int Proclamation { get; init; }
}

/// <summary>The played hero, leading an army at rest, holds camp game Game (an index into the games) for their soldiers.</summary>
public sealed record HoldCampGameCommand : SimCommand
{
    public int Game { get; init; }
}

/// <summary>The played hero pairs their birds A and B (rooster ids) for a chick.</summary>
public sealed record BreedRoostersCommand : SimCommand
{
    public int A { get; init; }

    public int B { get; init; }
}

/// <summary>The played hero steps into the wrestling ring of the town where they stand on its market day.</summary>
public sealed record WrestleCommand : SimCommand
{
}

/// <summary>The played hero buys a fighting cock at the cockpit where they stand: of line Fowl (an index into the lines), or with -1 the best they can afford.</summary>
public sealed record BuyRoosterCommand : SimCommand
{
    public int Fowl { get; init; } = -1;
}

/// <summary>The played hero feeds their bird Rooster (its id) to make it stronger.</summary>
public sealed record FeedRoosterCommand : SimCommand
{
    public int Rooster { get; init; }
}

/// <summary>The played hero sets their bird Rooster against the cockpit's champion on market day, staking Stake silver.</summary>
public sealed record FightRoosterCommand : SimCommand
{
    public int Rooster { get; init; }

    public int Stake { get; init; }
}

/// <summary>The played hero challenges the master of training hall Dojo (an index into the world's halls) in the town where they stand.</summary>
public sealed record ChallengeHallCommand : SimCommand
{
    public int Dojo { get; init; }
}

/// <summary>The played hero buys a torn treasure-map piece from the peddler of the town where they stand.</summary>
public sealed record BuyMapPieceCommand : SimCommand;

/// <summary>The played hero digs at the spot where they stand for treasure Treasure (an index into the world's treasures) of a whole map.</summary>
public sealed record DigTreasureCommand : SimCommand
{
    public int Treasure { get; init; }
}

/// <summary>The played hero enrols at training hall Dojo (an index into the world's halls) in the town where they stand.</summary>
public sealed record TrainAtDojoCommand : SimCommand
{
    public int Dojo { get; init; }
}

/// <summary>The played hero pays the teller where they stand to hear a fortune.</summary>
public sealed record AskFortuneCommand : SimCommand;

/// <summary>The played hero pairs their best grown stallion and mare for a foal.</summary>
public sealed record BreedHorsesCommand : SimCommand;

/// <summary>The army's commander (its court, or the played hero who leads it) calls a court member to ride beside the general as an officer, or sends one home.</summary>
public sealed record CallOfficerCommand : SimCommand
{
    public int ArmyId { get; init; }

    public int CharacterId { get; init; }

    /// <summary>True to send the officer away instead.</summary>
    public bool Dismiss { get; init; }
}
