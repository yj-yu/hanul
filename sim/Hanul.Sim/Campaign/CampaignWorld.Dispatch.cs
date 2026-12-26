using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

public readonly record struct FirstLetterOffer(int From, int To, int Faction);

public sealed record AcceptLetterCommand : SimCommand
{
    public required FirstLetterOffer Offer { get; init; }
}

public sealed record HandInLetterCommand : SimCommand
{
    public required int MissionId { get; init; }
}

public sealed partial class CampaignWorld
{
    private static readonly ContentId DispatchQuest = ContentId.Parse("core:quest/courier_sealed_letter");

    /// <summary>The receiving court wants its letter back. Looking at the offer never posts a mission or rolls a die.</summary>
    public FirstLetterOffer? FirstLetter(Character hero, bool initialClaim = false)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int from = hero.Region;
        bool pending = initialClaim && Tick == 0 && !IsHero(hero.Id);
        if (Day != 0 || (!pending && !IsHero(hero.Id)) || hero.Follows >= 0 || hero.Governs >= 0
            || hero.Post is not (CharacterPost.Drifter or CharacterPost.Courtier)
            || !HasTown(from) || !ValidFaction(_regions[from].Owner)
            || DailyObstacle(hero) is not null || LifeStateObstacle(hero) is not null || IsWorkingMarketShift(hero)
            || MissionOf(hero.Id) is not null || _missions.Any(m => m.OfferedTo == hero.Id && m.Quest == DispatchQuest)
            || !_content.TryGetQuest(DispatchQuest, out var def) || def is not { Kind: QuestKind.Courier, NeedsMen: 0 })
            return null;

        // A courtier may travel personally once the queued claim runs. Only use
        // permanent land links, revealed together by SeeAround at the first tick.
        if (!MayTravel(hero) && !(pending && hero.Post == CharacterPost.Courtier))
            return null;

        int owner = _regions[from].Owner;
        Explorer? explorer = ExplorerOf(hero.Id);
        FirstLetterOffer? chosen = null;
        (bool Foreign, int Time, int Region) best = default;
        foreach (int to in _links[from])
        {
            int court = _regions[to].Owner;
            if (from == to || !HasTown(to) || !ValidFaction(court) || RulerOf(court) is null
                || (court != owner && AtWar(owner, court))
                || explorer?.Regions[to] == RegionKnowledge.Unknown
                || Posted(court, MissionKind.Courier, to) || !CourtMayPost(court, def))
                continue;

            var candidate = new Mission(_nextMissionId, MissionKind.Courier, court, to, -1, Day, Day + def.Days,
                def.RewardSilver, def.RewardFame, def.Merit, def.Id, isPublic: true, offeredTo: hero.Id);
            if (TakeObstacle(hero, candidate) is not null) continue;
            var rank = (court != owner, RideTicks(hero, from, to), to);
            if (chosen.HasValue && rank.CompareTo(best) >= 0) continue;
            chosen = new FirstLetterOffer(from, to, court);
            best = rank;
        }
        return chosen;
    }

    private void AcceptLetter(AcceptLetterCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || FirstLetter(hero) != command.Offer)
            return;

        int id = _nextMissionId;
        Post(_content.GetQuest(DispatchQuest), command.Offer.Faction, command.Offer.To, -1, hero.Id);
        TakeMission(new TakeMissionCommand
        {
            Tick = Tick, PlayerId = command.PlayerId, Sequence = command.Sequence, CharacterId = hero.Id, MissionId = id,
        });
    }

    /// <summary>Hand a sealed letter to the destination office now. The daily automatic judgement still applies.</summary>
    public Mission? LetterToHandIn(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        return IsHero(hero.Id) && MissionOf(hero.Id) is { Kind: MissionKind.Courier, State: MissionState.Taken } mission
            && mission.Quest == DispatchQuest && Day <= mission.DueDay && hero.Region == mission.Region
            && HasTown(hero.Region) && _regions[hero.Region].Owner == mission.Faction
            && DailyObstacle(hero) is null && LifeStateObstacle(hero) is null && MayCarry(hero, mission)
            ? mission : null;
    }

    private void HandInLetter(HandInLetterCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is { } hero
            && LetterToHandIn(hero) is { } mission && mission.Id == command.MissionId)
            JudgeMission(mission);
    }
}
