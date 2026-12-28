using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

public enum LetterKind { Private, Petition }
public enum LetterStage { Outbound, Court, Returning, Delivered, Lost, Served, Returned, Expired }
public enum LetterReply { Pending, Help, Refuse, Report, Grant, Denied }

public readonly record struct LetterOffer(int Battle, int Hero, int Carer, int Guest, int From, int To, int Faction, int Tick);
public readonly record struct LetterMeal(int Army, int Portions, int Commodity, int FoodDays, int Silver, int Tick);
public readonly record struct HearthLetter(int Battle, int Hero, int Carer, int Guest, int From, int To, int Faction,
    LetterKind Kind, LetterStage Stage, LetterReply Reply, int Node, int Next, int Due, int Sent, int Tick,
    int Amount, int Court, int Sponsor, int Issuer, int Origin, int Portions, bool Collecting)
{
    public bool InTransit => Stage is LetterStage.Outbound or LetterStage.Court or LetterStage.Returning;
    public bool AwaitingSeal => Stage == LetterStage.Delivered && Reply == LetterReply.Grant;
}

public sealed record SendHearthLetterCommand : SimCommand
{
    public required LetterOffer Offer { get; init; }
    public required LetterKind Kind { get; init; }
}

public sealed record DecideLetterCommand : SimCommand
{
    public required HearthLetter Letter { get; init; }
    public required bool Share { get; init; }
    public LetterMeal? Meal { get; init; }
}

public sealed partial class CampaignWorld
{
    public const int LetterSealDays = 3;
    private const int LetterTravelDays = 14;
    private const int LetterKitchenCost = 4;
    private readonly List<HearthLetter> _letters = new();

    public HearthLetter? LetterFor(int hero)
    {
        for (int i = _letters.Count - 1; i >= 0; --i)
            if (_letters[i].Hero == hero)
                return _letters[i];
        return null;
    }

    private bool MayWriteFrom(Character hero, int region) =>
        hero.IsAlive && hero.Faction >= 0 && hero.HeldBy < 0 && hero.Follows < 0 && hero.TravelTo < 0
        && !IsBusy(hero) && !IsJailed(hero) && LocationOf(hero) == region
        && _regions[region].Owner == hero.Faction && LetterStopOpen(region)
        && (hero.Army < 0 || ArmyById(hero.Army) is { State: ArmyState.Idle, IsAlive: true, AtSea: false,
            Raiding: false, Delegated: false, Pursuing: < 0 } army && army.Node == region && army.General == hero.Id
            && army.Path.Count == 0 && army.Faction == hero.Faction);

    // A public appointment supplies a single address. The courier cannot follow a moving character.
    public LetterOffer? LetterOfferFor(int hero)
    {
        if (FruitFor(hero) is not { Stage: FruitStage.Delivered } fruit
            || Tick - fruit.Tick >= 30 * TicksPerDay || !IsHero(hero)
            || HearthFor(hero) is not { Stage: HearthStage.Lit } h || h.Battle != fruit.Battle
            || _letters.Exists(l => l.Battle == h.Battle)
            || CharacterById(hero) is not { } leader || leader.Faction != fruit.Faction
            || !MayWriteFrom(leader, fruit.To) && !MayWriteFrom(leader, fruit.Home)
            || RememberedCarer(h) != fruit.Carer || !LetterStopOpen(fruit.To)
            || _regions[fruit.To].Owner != fruit.Faction
            || CharacterById(fruit.Carer) is not { } carer || carer.Faction != fruit.Faction || IsHero(carer.Id)
            || CharacterById(h.Guest) is not { IsAlive: true, Faction: >= 0, Region: >= 0,
                Post: CharacterPost.Courtier or CharacterPost.Governor } guest
            || IsHero(guest.Id) || !CarerHere(guest.Id, guest.Region))
            return null;

        return new LetterOffer(h.Battle, hero, carer.Id, guest.Id, fruit.To, guest.Region, guest.Faction, Tick);
    }

    private void SendHearthLetter(SendHearthLetterCommand command)
    {
        var o = command.Offer;
        if (HeroOf(command.PlayerId) != o.Hero || !Enum.IsDefined(command.Kind) || LetterOfferFor(o.Hero) != o)
            return;
        int now = Tick + 1;
        var hero = CharacterById(o.Hero)!;
        int origin = LocationOf(hero);
        var letter = new HearthLetter(o.Battle, o.Hero, o.Carer, o.Guest, o.From, o.To, o.Faction,
            command.Kind, LetterStage.Outbound, LetterReply.Pending, origin, origin, now, now, now,
            0, -1, hero.Faction, -1, origin, 0, origin != o.From);
        _letters.Add(NextLeg(letter, letter.Collecting ? o.From : o.To, now));
    }

    private static HearthLetter StopLetter(HearthLetter l, LetterStage stage, int now) =>
        l with { Stage = stage, Tick = now, Next = l.Node, Due = now,
            Reply = stage == LetterStage.Lost ? LetterReply.Pending : l.Reply,
            Issuer = stage == LetterStage.Lost ? -1 : l.Issuer };

    private HearthLetter NextLeg(HearthLetter letter, int target, int now)
    {
        var (next, length) = LetterHop(letter.Node, target, now);
        int wait = Math.Max(TicksPerHour, length);
        if (next < 0 || (long)now + wait > letter.Sent + (long)LetterTravelDays * TicksPerDay)
            return StopLetter(letter, LetterStage.Lost, now);
        return letter with { Next = next, Due = now + wait, Tick = now };
    }

    private bool StillAtPost(HearthLetter l) =>
        CharacterById(l.Guest) is { Post: CharacterPost.Courtier or CharacterPost.Governor } guest
        && guest.Faction == l.Faction && CarerHere(l.Guest, l.To) && !IsHero(guest.Id);

    private bool PostAtPeace(HearthLetter l) => l.Faction == l.Sponsor || !AtWar(l.Sponsor, l.Faction);

    private HearthLetter ReadLetter(HearthLetter l, int now)
    {
        if (!StillAtPost(l))
            return StopLetter(l, LetterStage.Lost, now);
        var who = CharacterById(l.Guest)!;
        var host = CharacterById(l.Carer)!;
        var nature = PersonalityOf(who);
        int regard = who.RelationWith(l.Hero);
        int will = OpinionOf(who, host) + regard / 2 + nature.Honor / 4 + nature.Compassion / 5;
        bool hears = host.IsAlive && who.Nemesis != host.Id && who.Nemesis != l.Hero && regard >= 0
            && will >= 8 && who.RelationWith(host.Id) >= 0 && MissionOf(who.Id) == null
            && PostAtPeace(l);
        if (hears && l.Kind == LetterKind.Petition && who.Loyalty >= 35
            && (who.Post == CharacterPost.Governor || nature.Honor >= 0 || who.HasTrait(CharacterTrait.Ambitious))
            && CapitalOf(l.Faction) is >= 0 and var court)
            return NextLeg(l with { Stage = LetterStage.Court, Reply = LetterReply.Report, Court = court }, court, now);

        bool help = hears && l.Kind == LetterKind.Private && who.Silver >= PersonalSupportSilverTarget + LetterGift(l)
            && (!who.HasTrait(CharacterTrait.Greedy) || regard >= SwornRelation)
            && (who.Post != CharacterPost.Governor || l.Faction == l.Sponsor || who.Loyalty < 70);
        return NextLeg(l with { Stage = LetterStage.Returning, Reply = help ? LetterReply.Help : LetterReply.Refuse }, l.From, now);
    }

    private int LetterGift(HearthLetter l) => Math.Min(6, _hearthWages[l.Battle].Due);

    // A relief warrant permits one matching kitchen. Nothing is paid until the other party supplies the grain.
    private HearthLetter ReadPetition(HearthLetter l, int now)
    {
        var ruler = RulerOf(l.Faction);
        bool grant = PostAtPeace(l) && CapitalOf(l.Faction) == l.Court && StillAtPost(l)
            && ruler is { IsAlive: true, HeldBy: < 0 } && !IsHero(ruler.Id) && !IsJailed(ruler)
            && ruler.Nemesis != l.Guest && ruler.Nemesis != l.Carer
            && _factions[l.Faction].Silver >= LetterKitchenCost * 3
            && (ruler.HasTrait(CharacterTrait.Kind) || l.Faction == l.Sponsor
                || OpinionOf(l.Faction, l.Sponsor) >= 0 && PersonalityOf(ruler).Compassion >= 0);
        return NextLeg(l with { Stage = LetterStage.Returning, Reply = grant ? LetterReply.Grant : LetterReply.Denied,
            Issuer = grant ? ruler!.Id : -1 }, l.From, now);
    }

    private bool HostCanReceive(HearthLetter l) =>
        _regions[l.From].Owner == l.Sponsor && CarerHere(l.Carer, l.From)
        && CharacterById(l.Carer)!.Faction == l.Sponsor && !IsHero(l.Carer);

    private HearthLetter DeliverLetter(HearthLetter l, int now)
    {
        if (!HostCanReceive(l))
            return StopLetter(l, LetterStage.Lost, now);
        if (l.Reply == LetterReply.Help)
        {
            var sender = CharacterById(l.Guest)!;
            var host = CharacterById(l.Carer)!;
            int gift = LetterGift(l);
            // A signed personal remittance is drawn once, when presented at the receiving town.
            if (!sender.IsAlive || sender.HeldBy >= 0 || IsJailed(sender) || IsHero(sender.Id)
                || sender.Faction != l.Faction || !PostAtPeace(l) || sender.Silver < PersonalSupportSilverTarget + gift
                || host.Silver > int.MaxValue - gift)
                return StopLetter(l, LetterStage.Lost, now);
            ApplyPersonalSupport(host, sender, l.From, gift, true);
            l = l with { Amount = gift };
        }
        else if (l.Reply == LetterReply.Grant && !WarrantValid(l))
            l = l with { Reply = LetterReply.Denied, Issuer = -1 };
        return StopLetter(l, LetterStage.Delivered, now);
    }

    private void StepLetters()
    {
        int now = Tick + 1;
        for (int i = 0; i < _letters.Count; i++)
        {
            var l = _letters[i];
            if (l.AwaitingSeal && (now - l.Tick >= LetterSealDays * TicksPerDay || !WarrantValid(l)))
                _letters[i] = StopLetter(l, LetterStage.Expired, now);
            if (!l.InTransit || l.Due > now)
                continue;
            if (!LetterRoadOpen(l.Node, l.Next))
            {
                _letters[i] = StopLetter(l, LetterStage.Lost, now);
                continue;
            }
            l = l with { Node = l.Next };
            if (l.Collecting)
            {
                _letters[i] = l.Node != l.From ? NextLeg(l, l.From, now)
                    : HostCanReceive(l) ? NextLeg(l with { Collecting = false }, l.To, now)
                    : StopLetter(l, LetterStage.Lost, now);
                continue;
            }
            int target = l.Stage == LetterStage.Outbound ? l.To : l.Stage == LetterStage.Court ? l.Court : l.From;
            _letters[i] = l.Node != target ? NextLeg(l, target, now)
                : l.Stage == LetterStage.Outbound ? ReadLetter(l, now)
                : l.Stage == LetterStage.Court ? ReadPetition(l, now) : DeliverLetter(l, now);
        }
    }

    private bool WarrantValid(HearthLetter l) =>
        HostCanReceive(l) && PostAtPeace(l) && LetterStopOpen(l.From)
        && RulerOf(l.Faction) is { IsAlive: true, HeldBy: < 0 } ruler && ruler.Id == l.Issuer
        && !IsJailed(ruler) && !IsHero(ruler.Id)
        && CharacterById(l.Guest) is { IsAlive: true, HeldBy: < 0 } officer && officer.Faction == l.Faction
        && !IsJailed(officer) && officer.Post is CharacterPost.Courtier or CharacterPost.Governor;

    public LetterMeal? LetterMealFor(int hero)
    {
        if (LetterFor(hero) is not { AwaitingSeal: true } l || !WarrantValid(l)
            || !IsHero(hero) || CharacterById(hero) is not { Army: >= 0 } leader
            || !MayWriteFrom(leader, l.From) || leader.Faction != l.Sponsor
            || ArmyById(leader.Army) is not { Strength: > 0, Militia: false } army
            || army.Food < Fix64.One || IsDazed(army) || _cityRules is null
            || _factions[l.Faction].Silver < LetterKitchenCost || CityAt(l.From) is not { } city
            || city.Coffer > long.MaxValue - 100L * LetterKitchenCost)
            return null;

        int staple = -1;
        long need = 0;
        foreach (int c in _cityRules.KindMembers[(int)CommodityKind.Staple])
        {
            long deficit = city.Desired[c] - city.Stock[c];
            if (deficit > need)
            {
                staple = c;
                need = deficit;
            }
        }
        return staple < 0 ? null : new LetterMeal(army.Id, army.Strength, staple,
            army.Food.FloorToInt(), LetterKitchenCost, Tick);
    }

    private void DecideLetter(DecideLetterCommand command)
    {
        var l = command.Letter;
        if (!l.AwaitingSeal || HeroOf(command.PlayerId) != l.Hero || LetterFor(l.Hero) != l
            || !WarrantValid(l) || CharacterById(l.Hero) is not { IsAlive: true, HeldBy: < 0 } hero
            || IsJailed(hero) || hero.Faction != l.Sponsor)
            return;
        int index = _letters.IndexOf(l);
        if (!command.Share)
        {
            if (!command.Meal.HasValue)
                _letters[index] = StopLetter(l, LetterStage.Returned, Tick + 1);
            return;
        }

        if (command.Meal is not { } meal || LetterMealFor(l.Hero) != meal)
            return;
        var army = ArmyById(meal.Army)!;
        var city = CityAt(l.From)!;
        bool ready = FoodStatus(city, 0).HasRoomToFeedReturnees;
        army.Food -= Fix64.One;
        _factions[l.Faction].Silver -= meal.Silver;
        city.Coffer += 100L * meal.Silver;
        city.Stock[meal.Commodity] += (long)meal.Portions * SoldierGrain;
        _cityDirty = true;
        var food = FoodStatus(city, 0);
        if (!ready && food.HasRoomToFeedReturnees)
            RememberMarketRelief(city, hero, food.Coverage);
        // The friend's seal and the local governor's receipt can serve as a referral,
        // but only where the existing two-court rules allow it.
        var guest = CharacterById(l.Guest)!;
        var host = CharacterById(l.Carer)!;
        if (GoodTermsForReunion(host, guest))
            ReportReunionToCourts(host, guest, l.From, Day);
        _letters[index] = StopLetter(l with { Amount = meal.Silver, Portions = meal.Portions }, LetterStage.Served, Tick + 1);
    }
}
