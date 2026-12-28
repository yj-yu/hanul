using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

public enum TestimonyChoice { Serve, Supply, Leave }
public enum TestimonyStage { Heard, Serving, Kept, Supplied, Local, Broken, Mustered, Closed }

/// <summary>A town's last hearing for this general. Five is the number of shifts, never an inferred casualty count.</summary>
public readonly record struct Testimony(int Hero, int Witness, int Listener, int Town, int Region, int Faction,
    int PledgeDay, FieldKitchenChoice Meal, int Portions, int Silver, int Opened, int Tick, TestimonyStage Stage,
    int Diverted = 0, int Grain = 0, TestimonyStage Verdict = TestimonyStage.Heard)
{
    public int Muster => Opened + CampaignWorld.TicksPerDay;
    public int Due => Stage switch
    {
        TestimonyStage.Serving => Tick + CampaignWorld.ReliefHours * CampaignWorld.TicksPerHour,
        TestimonyStage.Mustered => Muster + CampaignWorld.TicksPerDay,
        TestimonyStage.Closed => Tick,
        _ => Muster,
    };
    public int Hands => Verdict is TestimonyStage.Kept or TestimonyStage.Supplied ? 0 : CampaignWorld.ReliefPlaces - Silver;
}

public sealed record AnswerTestimonyCommand : SimCommand
{
    public required Testimony Report { get; init; }
    public required TestimonyChoice Choice { get; init; }
}

public sealed partial class CampaignWorld
{
    public const int ReliefPlaces = 5;
    public const int ReliefHours = 3;
    private readonly List<Testimony> _testimonies = new();

    public Testimony? TestimonyFor(int hero)
    {
        foreach (var t in _testimonies)
            if (t.Hero == hero) return t;
        return null;
    }

    // Look only at this midnight's actual meetings, after the officer stood down. A simulation
    // reader may clear the public event buffer every tick or keep it for several days.
    private void HearReturningOfficers(int first)
    {
        for (int i = first; i < _events.Count; ++i)
        {
            var e = _events[i];
            if (e.Kind != CampaignEventKind.OfficerLeft || e.Value != (int)OfficerParting.Peace
                || LetterFor(e.CharacterB) is not { InTransit: false, AwaitingSeal: false } letter
                || letter.Stage == LetterStage.Lost || letter.From != e.Region || !IsHero(letter.Hero)
                || CharacterById(e.CharacterA) is not { } witness || witness.Id == letter.Carer || witness.Id == letter.Guest
                || !FreeAtPost(witness, e.Region, letter.Sponsor) || _regions[e.Region].Owner != letter.Sponsor
                || CharacterById(letter.Hero) is not { IsAlive: true } hero || hero.Faction != witness.Faction
                || CharacterById(letter.Carer) is not { } carer || CharacterById(letter.Guest) is not { } guest
                || !carer.IsSwornTo(guest.Id) || !guest.IsSwornTo(carer.Id)
                || LastPledge(hero.Id) is not { Kind: MemoryKind.BattlePledgeBroken, Value: (int)BattlePledge.Homecoming } last
                || last.Other != witness.Id
                || RememberedPledge(witness.Id, hero.Id) is not { Kind: MemoryKind.WitnessedBattlePledgeBroken } seen
                || seen.Day != last.Day || seen.Region != last.Region || seen.Value != last.Value)
                continue;

            var prior = TestimonyFor(hero.Id);
            if (prior is { } old && (old.Stage != TestimonyStage.Closed || old.PledgeDay >= last.Day)
                || _testimonies.Exists(t => t.Town == e.Region && t.Stage != TestimonyStage.Closed))
                continue;

            // Only a meal this witness remembers after signing this particular order counts.
            var meal = FieldKitchenChoice.Keep;
            int portions = 0;
            var memories = SoulOf(witness.Id)!.Memories;
            for (int m = memories.Count - 1; m >= 0; --m)
            {
                Memory memory = memories[m];
                if (memory == seen || memory.Day < seen.Day) break;
                if (memory.Other != hero.Id || memory.Region != seen.Region || memory.Day != seen.Day || memory.Value <= 0)
                    continue;
                if (memory.Kind is MemoryKind.WitnessedKitchenVillage or MemoryKind.WitnessedKitchenWounded)
                {
                    meal = memory.Kind == MemoryKind.WitnessedKitchenVillage ? FieldKitchenChoice.Share : FieldKitchenChoice.Tend;
                    portions = memory.Value;
                    break;
                }
            }

            Character? listener = null;
            int best = int.MinValue;
            for (int j = i + 1; j < _events.Count; ++j)
            {
                var talk = _events[j];
                if (talk.Kind != CampaignEventKind.SoulsMet || talk.Region != e.Region) continue;
                int id = talk.CharacterA == witness.Id ? talk.CharacterB : talk.CharacterB == witness.Id ? talk.CharacterA : -1;
                if (id != carer.Id && id != guest.Id) continue;
                var friend = _people[id];
                if (!FreeAtPost(friend, e.Region, witness.Faction) || friend.Stress >= 85 || friend.Silver < 2)
                    continue;
                // The old nurse understands the ward. For grain shared outside the walls
                // a relative in that town is a better confidant, especially one denied leave.
                int affinity = OpinionOf(witness, friend) + OpinionOf(friend, witness) / 2;
                if (meal == FieldKitchenChoice.Tend && id == carer.Id) affinity += 35;
                if (meal == FieldKitchenChoice.Share && CharacterById(friend.Spouse) is { IsAlive: true } spouse
                    && LocationOf(spouse) == last.Region)
                {
                    affinity += 15;
                    if (SpouseVisitFor(hero.Id) is { Broken: true } visit && visit.Friend == id) affinity += 20;
                }
                if (meal == FieldKitchenChoice.Keep) affinity += PersonalityOf(friend).Honor / 3;
                if (affinity < 0 || affinity < best || affinity == best && listener != null && listener.Id < id)
                    continue;
                listener = friend;
                best = affinity;
            }
            if (listener is null) continue;

            // A shift costs one silver. Ambitious magistrates can make a public subscription.
            // A courtier who was refused support protects more of their own purse.
            var nature = PersonalityOf(listener);
            bool declined = SoulOf(listener.Id)!.Memories.Any(m => m.Kind == MemoryKind.PersonalSupportTurnedDown
                && m.Other == (listener.Id == guest.Id ? carer.Id : guest.Id) && Day - m.Day < 30);
            int paid = 1 + (AimOf(listener)?.Kind == AimKind.Duty || nature.Honor > 30 ? 1 : 0)
                + (listener.Post == CharacterPost.Governor && AimOf(listener)?.Kind == AimKind.Rank ? 2 : 0)
                + (nature.Compassion > 30 ? 1 : 0) + (meal == FieldKitchenChoice.Share ? 1 : 0) - (declined ? 1 : 0);
            paid = Math.Clamp(paid, 1, Math.Min(4, listener.Silver - 1));
            listener.Silver -= paid;
            if (prior is { } previous) _testimonies.Remove(previous);
            _testimonies.Add(new Testimony(hero.Id, witness.Id, listener.Id, e.Region, seen.Region, witness.Faction,
                seen.Day, meal, portions, paid, Tick + 1, Tick + 1, TestimonyStage.Heard));
        }
    }

    private bool CanWorkInHall(Testimony t) =>
        IsHero(t.Hero) && CharacterById(t.Hero) is { } hero && hero.Faction == t.Faction && TakingWatch(hero.Id, t.Town)
        && !IsWorkingMarketShift(hero) && (hero.Army < 0 || ArmyById(hero.Army) is { } army && !IsDazed(army));

    private int ReliefStaple(int town)
    {
        if (_cityRules is null || CityAt(town) is not { } city) return -1;
        int staple = -1;
        long need = long.MinValue;
        foreach (int c in _cityRules.KindMembers[(int)CommodityKind.Staple])
        {
            long deficit = city.Desired[c] - city.Stock[c];
            if (city.Desired[c] > 0 && deficit > need)
            {
                staple = c;
                need = deficit;
            }
        }
        return staple;
    }

    public bool CanAnswerTestimony(Testimony t, TestimonyChoice choice)
    {
        if (t.Stage != TestimonyStage.Heard || TestimonyFor(t.Hero) != t || !CanWorkInHall(t)) return false;
        return choice switch
        {
            TestimonyChoice.Leave => true,
            TestimonyChoice.Serve => t.Muster - Tick >= ReliefHours * TicksPerHour,
            TestimonyChoice.Supply => ArmyById(_people[t.Hero].Army) is { Militia: false, Strength: > 0 } army
                && army.Food >= Fix64.One && ReliefStaple(t.Town) >= 0,
            _ => false,
        };
    }

    private void AnswerTestimony(AnswerTestimonyCommand command)
    {
        var t = command.Report;
        if (HeroOf(command.PlayerId) != t.Hero || !CanAnswerTestimony(t, command.Choice)) return;
        int index = _testimonies.IndexOf(t);
        if (command.Choice == TestimonyChoice.Serve)
        {
            _testimonies[index] = t with { Stage = TestimonyStage.Serving, Tick = Tick };
            return;
        }
        var decision = TestimonyStage.Local;
        int portions = 0;
        if (command.Choice == TestimonyChoice.Supply)
        {
            var army = ArmyById(_people[t.Hero].Army)!;
            portions = army.Strength;
            var city = CityAt(t.Town)!;
            city.Stock[ReliefStaple(t.Town)] += (long)portions * SoldierGrain;
            _cityDirty = true;
            army.Food -= Fix64.One;
            decision = TestimonyStage.Supplied;
        }
        _testimonies[index] = t with { Stage = decision, Verdict = decision, Tick = Tick + 1, Grain = portions };
    }

    // Called before daily levies so the final possible watch tick still counts.
    private void StepReliefShifts()
    {
        int now = Tick + 1;
        for (int i = 0; i < _testimonies.Count; ++i)
        {
            var t = _testimonies[i];
            if (t.Stage == TestimonyStage.Closed) continue;
            if (_regions[t.Town].Owner != t.Faction)
            {
                _testimonies[i] = t with { Stage = TestimonyStage.Closed, Tick = now };
                continue;
            }
            if (t.Stage != TestimonyStage.Serving) continue;
            bool stayed = CanWorkInHall(t);
            if (stayed && now < t.Due) continue;
            var decision = stayed ? TestimonyStage.Kept : TestimonyStage.Broken;
            _testimonies[i] = t with { Stage = decision, Verdict = decision, Tick = now };
        }
    }

    // Take the workers out of the real levy pool before reinforcement. They are civilians
    // for one day, then return once, to the same friendly town and subject to its normal cap.
    private void MusterReliefShifts()
    {
        int now = Tick + 1;
        for (int i = 0; i < _testimonies.Count; ++i)
        {
            var t = _testimonies[i];
            if (t.Stage == TestimonyStage.Closed || t.Due != now) continue;
            var town = _regions[t.Town];
            if (t.Stage == TestimonyStage.Mustered)
            {
                town.Recruits = Math.Min(RecruitCap(t.Town), town.Recruits + t.Diverted);
                _testimonies[i] = t with { Stage = TestimonyStage.Closed, Tick = now };
                continue;
            }
            int diverted = Math.Min(town.Recruits, t.Hands);
            town.Recruits -= diverted;
            _testimonies[i] = t with { Stage = TestimonyStage.Mustered, Tick = now, Diverted = diverted,
                Verdict = t.Stage == TestimonyStage.Heard ? TestimonyStage.Local : t.Verdict };
        }
    }
}
