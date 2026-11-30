using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.Ai;

/// <summary>The court's stratagems: tricks of war near its armies, plots and talk against its foes, now and then a war stirred between others.</summary>
public sealed partial class CampaignAi
{
    /// <summary>Silver a court keeps in hand before it pays for stratagems.</summary>
    private const int StratagemReserve = 150;

    /// <summary>
    /// At most one stratagem a sitting. At war, generals near the foe try false orders on an army marching on the
    /// court's land, fire the supplies of a well-fed one, or lie in wait where the foe is coming; the spymaster works
    /// on the foe's wavering generals, slanders the foe's ruler and unsettles the foe's towns. At peace, a ruler of
    /// little honour sets a rival neighbour against someone else, and an obscure ruler with a full treasury has their
    /// name sung. Every pick asks for fair odds, so a court of dull wits mostly leaves it alone.
    /// </summary>
    private void Stratagems(CampaignWorld world, Character ruler, List<SimCommand> commands)
    {
        if (world.Day % 3 != Faction % 3 || world.Factions[Faction].Silver < StratagemReserve)
        {
            return;
        }

        Character schemer = world.SpymasterOf(Faction) ?? ruler;
        bool atWar = false;
        for (int g = 0; g < world.Factions.Count; g++)
        {
            atWar |= g != Faction && world.AtWar(Faction, g);
        }

        if (atWar)
        {
            if (TricksOfWar(world, commands))
            {
                return;
            }

            if (world.Day % 15 == Faction % 15 && WorkOnEnemyGenerals(world, schemer, commands))
            {
                return;
            }

            int enemy = WeakestEnemy(world);
            if (enemy >= 0 && world.Day % 21 == Faction % 21 && world.RulerOf(enemy) is { } foe && Try(world, schemer, WileKind.Slander, foe.Id, -1, commands))
            {
                return;
            }

            if (enemy >= 0 && world.Day % 30 == (Faction * 7) % 30)
            {
                Try(world, schemer, WileKind.Unrest, enemy, -1, commands);
            }

            return;
        }

        AiPersonality nature = world.PersonalityOf(ruler);
        if (world.Day % 45 == (Faction * 11) % 45 && nature.Honor < 0 && nature.Greed + nature.Boldness > 0)
        {
            StirRivals(world, schemer, commands);
            return;
        }

        if (world.Day % 60 == (Faction * 13) % 60 && ruler.Fame < 40 && world.Factions[Faction].Silver > 400)
        {
            Try(world, schemer, WileKind.Praise, ruler.Id, -1, commands);
        }
    }

    /// <summary>Tries a stratagem through the person when it is open to them and the odds are fair; true when the order went out.</summary>
    private bool Try(CampaignWorld world, Character owner, WileKind kind, int target, int other, List<SimCommand> commands, int odds = 45)
    {
        if (world.StratagemObstacle(owner, kind, target, other, Faction) is not null || world.StratagemOdds(owner, kind, target) < odds)
        {
            return false;
        }

        commands.Add(new StratagemCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, OwnerId = owner.Id, Kind = kind, Target = target, Other = other });
        return true;
    }

    /// <summary>Generals within reach of an enemy army: false orders, fired supplies, or an ambush where the foe is heading.</summary>
    private bool TricksOfWar(CampaignWorld world, List<SimCommand> commands)
    {
        IReadOnlyList<Army> armies = world.Armies;
        for (int i = 0; i < armies.Count; i++)
        {
            Army mine = armies[i];
            if (!mine.IsAlive || mine.Faction != Faction || mine.Militia || mine.Delegated || mine.Node < 0 || world.CharacterById(mine.General) is not { IsAlive: true } general
                || world.IsHero(general.Id))
            {
                continue;
            }

            for (int k = 0; k < armies.Count; k++)
            {
                Army theirs = armies[k];
                if (!theirs.IsAlive || theirs.Militia || theirs.Free || !world.AtWar(Faction, theirs.Faction) || theirs.State == ArmyState.InBattle)
                {
                    continue;
                }

                int there = theirs.Node >= 0 ? theirs.Node : theirs.EdgeTo;
                if (there < 0 || world.Hops(mine.Node, there) > 2)
                {
                    continue;
                }

                bool comingForUs = false;
                bool comingHere = false;
                for (int p = 0; p < theirs.Path.Count; p++)
                {
                    comingForUs |= world.Regions[theirs.Path[p]].Owner == Faction;
                    comingHere |= theirs.Path[p] == mine.Node;
                }

                if (comingHere && mine.Path.Count == 0 && Try(world, general, WileKind.Ambush, mine.Node, -1, commands, 50))
                {
                    return true;
                }

                if (comingForUs && Try(world, general, WileKind.FalseOrders, theirs.Id, -1, commands))
                {
                    return true;
                }

                if (theirs.Food.FloorToInt() > 6 && Try(world, general, WileKind.Sabotage, theirs.Id, -1, commands))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>A wavering enemy general is won over; a steadier one is set against their lord.</summary>
    private bool WorkOnEnemyGenerals(CampaignWorld world, Character schemer, List<SimCommand> commands)
    {
        IReadOnlyList<Character> people = world.People;
        for (int i = 0; i < people.Count; i++)
        {
            Character person = people[i];
            if (!person.IsAlive || person.Post != CharacterPost.General || !world.AtWar(Faction, person.Faction) || world.IsHero(person.Id))
            {
                continue;
            }

            if (person.Loyalty < 45 && Try(world, schemer, WileKind.Defect, person.Id, -1, commands))
            {
                return true;
            }

            if (person.Loyalty < 70 && Try(world, schemer, WileKind.Discord, person.Id, -1, commands, 50))
            {
                return true;
            }
        }

        return false;
    }

    private int WeakestEnemy(CampaignWorld world)
    {
        int pick = -1;
        int least = int.MaxValue;
        for (int g = 0; g < world.Factions.Count; g++)
        {
            if (g != Faction && world.AtWar(Faction, g) && world.Strength(g) < least)
            {
                least = world.Strength(g);
                pick = g;
            }
        }

        return pick;
    }

    /// <summary>The neighbour the court likes least is told that another of its neighbours insulted it.</summary>
    private void StirRivals(CampaignWorld world, Character schemer, List<SimCommand> commands)
    {
        int rival = -1;
        int worst = -10;
        int n = world.Factions.Count;
        for (int g = 0; g < n; g++)
        {
            if (g != Faction && world.Neighbours(Faction, g) && world.OpinionOf(Faction, g) < worst)
            {
                worst = world.OpinionOf(Faction, g);
                rival = g;
            }
        }

        if (rival < 0)
        {
            return;
        }

        for (int c = 0; c < n; c++)
        {
            if (c != Faction && c != rival && world.Neighbours(rival, c) && !world.Allied(Faction, c) && world.StanceOf(rival, c) == Stance.Peace
                && Try(world, schemer, WileKind.Provoke, rival, c, commands))
            {
                return;
            }
        }
    }
}
