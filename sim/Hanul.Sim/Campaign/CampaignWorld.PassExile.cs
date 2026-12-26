using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    // Only households that the sack already displaces may set out. A capable adult
    // who saw the column leave provisions knows whom to seek in the next town.
    private void FollowPassHousehold(Manor manor, int fleeing, int captor)
    {
        if (fleeing == 0 || _passCommands.Count == 0)
            return;
        for (int i = _passCommands.Count - 1; i >= 0; i--)
        {
            var p = _passCommands[i];
            if (!p.Active || p.Order != PassOrder.Hold || p.Region != manor.Region || p.Grain <= 0 || p.Exile >= 0
                || ArmyById(p.Winner) is not { IsAlive: true } victor || victor.Faction != captor || victor.Node != manor.Region
                || CharacterById(p.Commander) is not { IsAlive: true, Faction: >= 0 } hero
                || _regions[p.Refuge].Owner != hero.Faction || !HasTown(p.Refuge))
                continue;
            // Individuals can flee across the front even when trade caravans cannot.
            // A bandit camp, closed pass or famine at the destination still stops the journey.
            int road = WayBetween(p.Region, p.Refuge);
            var market = MarketFoodAt(p.Refuge);
            if ((road >= 0 && _ways[road].Camp > 0) || market.Demand <= 0 || market.InCrisis
                || (SeasonalCrossingSeason(p.Region, p.Refuge) is not null
                    && !CanCompleteSeasonalCrossing(p.Region, p.Refuge, Tick, TravelTicks(p.Region, p.Refuge))))
                continue;
            Commoner? best = null;
            for (int j = manor.People.Count - fleeing; j < manor.People.Count; j++)
            {
                var c = manor.People[j];
                if (c.AgeAt(Day, DaysPerYear) < Character.AdultAge || (c.BestTalent < PromotionTalent && c.Talents < PromotionTalents))
                    continue;
                if (best is null || c.Talents > best.Talents || (c.Talents == best.Talents && c.Id < best.Id))
                    best = c;
            }
            if (best is null)
                return;

            var culture = _content.GetCulture(ContentId.Parse(manor.Culture));
            var person = new Character(_people.Count, culture.Id, best.Sex, best.GivenName, best.FamilyName,
                culture.NameRules.FamilyFirst, culture.NameRules.Separator, best.BirthDay)
            {
                Post = CharacterPost.Drifter, Region = p.Region,
            };
            SetCommonerAbilities(person, best);
            FounderLooks(person);
            AddPerson(person);
            FoundHouse(best.FamilyName, culture.Id, person);
            EnsureSouls();
            Record(person, DeedKind.RoseFromCommons, p.Region);
            StartMarketJourney(person, p.Refuge);
            _passCommands[i] = p with { Exile = person.Id, Shelter = p.Refuge };
            return;
        }
    }

    private const uint PassExileTag = 0x31585350; // PSX1

    // People, houses and journeys are already saved. Only link the flight to its original battle.
    private SimWriter? PassExileBlock()
    {
        SimWriter? block = null;
        foreach (var p in _passCommands)
        {
            if (p.Exile < 0)
                continue;
            block ??= new SimWriter();
            block.WriteInt32(p.Battle);
            block.WriteInt32(p.Exile);
            block.WriteInt32(p.Shelter);
        }
        return block;
    }

    private void LoadPassExiles(SimReader reader)
    {
        if (!reader.TryReadTag(PassExileTag))
            return;
        var input = new SimReader(reader.ReadBytes());
        const int size = 3 * sizeof(int);
        if (input.Remaining == 0 || input.Remaining % size != 0 || input.Remaining / size > _passCommands.Count)
            throw new InvalidDataException("Invalid flight ledger size.");
        var seen = new HashSet<int>();
        while (!input.EndOfData)
        {
            int battle = input.ReadInt32(), exile = input.ReadInt32(), shelter = input.ReadInt32();
            int index = _passCommands.FindIndex(p => p.Battle == battle);
            if (index < 0 || !seen.Add(exile) || CharacterById(exile) is null ||
                _passCommands[index] is not { Order: PassOrder.Hold, Grain: > 0, Exile: -1 } p
                || p.Refuge != shelter || p.Commander == exile || p.General == exile)
                throw new InvalidDataException("Invalid flight ledger entry.");
            _passCommands[index] = p with { Exile = exile, Shelter = shelter };
        }
    }
}
