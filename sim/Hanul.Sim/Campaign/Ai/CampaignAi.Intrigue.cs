using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.Ai;

/// <summary>The court's intrigue, decided at the daily sitting by the ruler's nature.</summary>
public sealed partial class CampaignAi
{
    /// <summary>
    /// A spymaster for an empty seat, answers to factions and court events, hooks called in on the wavering, a legacy
    /// when renown allows, a plot now and then as the ruler's nature leads, and a claim pressed on a weaker neighbour.
    /// </summary>
    private void Intrigue(CampaignWorld world, Character? ruler, List<SimCommand> commands)
    {
        AnswerCourtEvents(world, commands);
        if (ruler is null || !ruler.IsAlive || world.IsHero(ruler.Id))
        {
            // A played ruler's court is the player's to run.
            return;
        }

        if (world.SpymasterOf(Faction) is null)
        {
            Character? pick = null;
            int best = -1;
            IReadOnlyList<Character> people = world.People;
            for (int i = 0; i < people.Count; i++)
            {
                Character person = people[i];
                if (person.IsAlive && person.Faction == Faction && person.Post is CharacterPost.Courtier or CharacterPost.Governor && !world.IsHero(person.Id)
                    && person.Wisdom * 2 + person.Charm > best)
                {
                    best = person.Wisdom * 2 + person.Charm;
                    pick = person;
                }
            }

            if (pick is not null)
            {
                commands.Add(new AppointSpymasterCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CharacterId = pick.Id });
            }
        }

        AnswerFactions(world, ruler, commands);
        CallInHooks(world, ruler, commands);
        House? house = world.HouseOf(ruler);
        if (house is not null && house.Head == ruler.Id)
        {
            LegacyTrack track = CampaignWorld.PreferredLegacy(house, ruler);
            if (house.Legacy(track) < House.MaxLegacy && house.Renown >= house.LegacyCost(track))
            {
                commands.Add(new UnlockLegacyCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, HouseId = house.Id, Track = track });
            }
        }

        if (world.Day % 5 == Faction % 5 && world.SchemesOf(ruler.Id) < CampaignWorld.MaxSchemesPerPerson)
        {
            Plot(world, ruler, commands);
        }

        if (world.Day % 8 == (Faction + 4) % 8)
        {
            PressClaims(world, commands);
        }

        ExposeEnemies(world, ruler, commands);
        Stratagems(world, ruler, commands);
    }

    private void AnswerCourtEvents(CampaignWorld world, List<SimCommand> commands)
    {
        IReadOnlyList<PendingCourtEvent> pending = world.PendingCourtEvents;
        for (int i = 0; i < pending.Count; i++)
        {
            if (pending[i].Court == Faction && !world.IsHero(pending[i].Subject))
            {
                commands.Add(new ChooseCourtEventCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, EventId = pending[i].Id, Option = world.CourtEventAiChoice(pending[i]) });
            }
        }
    }

    /// <summary>A demand is met when the faction is the stronger, or near it and the ruler is cautious; otherwise the ruler risks it.</summary>
    private void AnswerFactions(CampaignWorld world, Character ruler, List<SimCommand> commands)
    {
        IReadOnlyList<CourtFaction> factions = world.CourtFactions;
        for (int i = 0; i < factions.Count; i++)
        {
            CourtFaction faction = factions[i];
            if (faction.Court != Faction || faction.DemandDay < 0)
            {
                continue;
            }

            // A bold ruler calls the bluff of a strong faction; a timid or clear-headed one gives way sooner.
            AiPersonality nature = world.PersonalityOf(ruler);
            int percent = world.FactionPowerPercent(faction);
            bool accept = percent >= 60 + (nature.Boldness - nature.Rationality) / 8 || (ruler.HasTrait(CharacterTrait.Cautious) && percent >= 45);
            commands.Add(new AnswerFactionCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, CourtFactionId = faction.Id, Accept = accept });
        }
    }

    /// <summary>A hook on a wavering member of the court is called in for loyalty; one on an able drifter, for service.</summary>
    private void CallInHooks(CampaignWorld world, Character ruler, List<SimCommand> commands)
    {
        IReadOnlyList<Hook> hooks = world.Hooks;
        for (int i = 0; i < hooks.Count; i++)
        {
            Hook hook = hooks[i];
            if (hook.Holder != ruler.Id)
            {
                continue;
            }

            Character? target = world.CharacterById(hook.Target);
            if (target is null || !target.IsAlive)
            {
                continue;
            }

            if (target.Faction == Faction && (target.Loyalty < 35 || world.CourtFactionOf(target.Id) is not null) && world.HookObstacle(hook, HookDemand.Loyalty) is null)
            {
                commands.Add(new UseHookCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, HolderId = ruler.Id, TargetId = target.Id, Demand = HookDemand.Loyalty });
                return;
            }

            if (target.Post == CharacterPost.Drifter && target.AbilitySum >= 250 && world.HookObstacle(hook, HookDemand.Service) is null)
            {
                commands.Add(new UseHookCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, HolderId = ruler.Id, TargetId = target.Id, Demand = HookDemand.Service });
                return;
            }
        }
    }

    /// <summary>
    /// The ruler's plots: win over a faction's leader (or, if cruel, be rid of them), spin a network in an enemy's
    /// court, forge a claim on a weaker neighbour's richest border region, and for the cruel, an enemy ruler's death.
    /// </summary>
    private void Plot(CampaignWorld world, Character ruler, List<SimCommand> commands)
    {
        // Killing is for the hard of heart: compassion or honour stays the hand, and acting against them costs stress.
        AiPersonality nature = world.PersonalityOf(ruler);
        bool gentle = ruler.HasTrait(CharacterTrait.Kind) || ruler.HasTrait(CharacterTrait.Pious) || nature.Compassion >= 40 || nature.Honor >= 60;
        bool ruthless = !gentle && (ruler.HasTrait(CharacterTrait.Cruel) || ruler.HasTrait(CharacterTrait.Ambitious) || nature.Compassion <= -40 || nature.Vengefulness >= 50);
        IReadOnlyList<CourtFaction> factions = world.CourtFactions;
        for (int i = 0; i < factions.Count; i++)
        {
            CourtFaction faction = factions[i];
            if (faction.Court != Faction)
            {
                continue;
            }

            SchemeKind kind = ruthless && faction.Discontent >= 60 ? SchemeKind.Murder : SchemeKind.Sway;
            if (TryScheme(world, ruler, kind, faction.Leader, -1, commands))
            {
                return;
            }
        }

        // The wavering are won over before they are lost: the least loyal general or governor first.
        Character? wavering = null;
        IReadOnlyList<Character> people = world.People;
        for (int i = 0; i < people.Count; i++)
        {
            Character person = people[i];
            if (person.IsAlive && person.Faction == Faction && person.Post is CharacterPost.General or CharacterPost.Governor && person.Loyalty < 45
                && (wavering is null || person.Loyalty < wavering.Loyalty))
            {
                wavering = person;
            }
        }

        if (wavering is not null && TryScheme(world, ruler, SchemeKind.Sway, wavering.Id, -1, commands))
        {
            return;
        }

        int n = world.Factions.Count;
        for (int g = 0; g < n; g++)
        {
            if (g != Faction && world.AtWar(Faction, g) && !world.HasNetwork(Faction, g) && TryScheme(world, ruler, SchemeKind.Network, g, -1, commands))
            {
                return;
            }
        }

        if (ruthless)
        {
            for (int g = 0; g < n; g++)
            {
                Character? enemy = world.RulerOf(g);
                if (g != Faction && world.AtWar(Faction, g) && enemy is not null && enemy.IsAlive && ruler.RelationWith(enemy.Id) <= -30 + nature.Vengefulness / 5
                    && TryScheme(world, ruler, SchemeKind.Murder, enemy.Id, -1, commands))
                {
                    return;
                }
            }
        }

        if (ruler.Wisdom >= 40 || ruler.HasTrait(CharacterTrait.Ambitious))
        {
            int mine = Math.Max(1, world.Strength(Faction));
            int target = -1;
            int richest = -1;
            for (int r = 0; r < world.RegionCount; r++)
            {
                int owner = world.Regions[r].Owner;
                if (owner < 0 || owner == Faction || world.AtTruce(Faction, owner) || world.Strength(owner) * 10 > mine * 12 || world.HasRegionClaim(ruler.Id, r)
                    || world.PressableClaim(Faction, r) is not null || !Borders(world, r))
                {
                    continue;
                }

                int food = world.Regions[r].Food;
                if (food > richest)
                {
                    richest = food;
                    target = r;
                }
            }

            if (target >= 0)
            {
                TryScheme(world, ruler, SchemeKind.Fabricate, -1, target, commands);
            }
        }
    }

    private bool Borders(CampaignWorld world, int region)
    {
        IReadOnlyList<int> links = world.LinksOf(region);
        for (int k = 0; k < links.Count; k++)
        {
            if (world.Regions[links[k]].Owner == Faction)
            {
                return true;
            }
        }

        return false;
    }

    private bool TryScheme(CampaignWorld world, Character ruler, SchemeKind kind, int target, int region, List<SimCommand> commands)
    {
        if (world.SchemeObstacle(ruler, kind, target, region) is not null)
        {
            return false;
        }

        commands.Add(new StartSchemeCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, OwnerId = ruler.Id, Kind = kind, Target = target, Region = region });
        return true;
    }

    /// <summary>Claims are pressed on a neighbour no stronger than a fifth over the court's own strength, when the court is rested and at war with nobody else.</summary>
    private void PressClaims(CampaignWorld world, List<SimCommand> commands)
    {
        int mine = Math.Max(1, world.Strength(Faction));
        int wars = 0;
        for (int g = 0; g < world.Factions.Count; g++)
        {
            if (g != Faction && world.AtWar(Faction, g))
            {
                wars++;
            }
        }

        if (world.WearinessOf(Faction) >= 25)
        {
            return;
        }

        IReadOnlyList<Claim> claims = world.Claims;
        for (int i = 0; i < claims.Count; i++)
        {
            int region = claims[i].Region;
            if (region < 0 || world.PressableClaim(Faction, region) != claims[i])
            {
                continue;
            }

            int owner = world.Regions[region].Owner;
            bool pressing = false;
            foreach (ClaimWar war in world.ClaimWars)
            {
                pressing |= war.Attacker == Faction && war.Region == region;
            }

            bool fight = world.AtWar(Faction, owner) || (wars == 0 && !world.AtTruce(Faction, owner) && world.Strength(owner) * 10 <= mine * 12);
            if (!pressing && fight)
            {
                commands.Add(new PressClaimCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = region });
                return;
            }
        }
    }

    /// <summary>The dark deeds of an enemy's ruler, once the court knows them, are told to the world.</summary>
    private void ExposeEnemies(CampaignWorld world, Character ruler, List<SimCommand> commands)
    {
        IReadOnlyList<Secret> secrets = world.Secrets;
        for (int i = 0; i < secrets.Count; i++)
        {
            Secret secret = secrets[i];
            Character? owner = world.CharacterById(secret.Owner);
            if (owner is null || !secret.Knows(ruler.Id) || owner.Post != CharacterPost.Ruler || !world.AtWar(Faction, owner.Faction)
                || secret.Kind is not (SecretKind.Murder or SecretKind.Lover))
            {
                continue;
            }

            commands.Add(new ExposeSecretCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, HolderId = ruler.Id, SecretId = secret.Id });
            return;
        }
    }
}
