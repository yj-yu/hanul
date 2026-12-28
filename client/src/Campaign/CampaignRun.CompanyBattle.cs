using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

internal sealed record CompanionBattle(int Person, int Hero, int Region, int Refuge, int Tick, bool Won, bool Fallen, bool Captive);

public sealed partial class CampaignRun
{
    // A defeated general can be unseated before the result is delivered.
    // Keep the names from the order of battle until both armies have settled.
    private (int Person, int Battles)[] MusterCompanions(int commander)
    {
        if (!HeroMode || commander != HeroId) return [];
        var party = new List<Character>();
        World.CompanionsOf(commander, party);
        return party.Select(p => (p.Id, p.Battles)).ToArray();
    }

    private SavedComrade[] CountCompanions((int Person, int Battles)[] muster, LandBattleResolution result, int army)
    {
        if (muster.Length == 0 || result.WinningArmy < 0) return [];
        var results = new List<SavedComrade>(muster.Length);
        foreach (var (id, before) in muster)
        {
            if (World.CharacterById(id) is not { } p || p.Battles <= before) continue;
            var fate = result.WinningArmy == army ? CompanionFate.Survived
                : !p.IsAlive ? CompanionFate.Fallen
                : p.Post == CharacterPost.Prisoner ? CompanionFate.Captured : CompanionFate.Survived;
            results.Add(new(id, fate));
        }
        return results.ToArray();
    }

    private SavedBattleReview? _lastCompanyReview;
    private CompanionBattle[] _lastCompany = [];

    // Read the existing report after a load or a change of scene. Never
    // recreate followers, or carry a previous commander's losses into a new life.
    internal IReadOnlyList<CompanionBattle> CompanyBattle
    {
        get
        {
            if (!HeroMode) return [];
            for (int i = _recentBattleReviews.Count - 1; i >= 0; i--)
            {
                var report = _recentBattleReviews[i];
                if (report.Commander != HeroId) continue;
                if (World.Tick - report.Tick > SavedBattleReview.Lifetime || report.Company.Count == 0) return [];
                if (!ReferenceEquals(report, _lastCompanyReview))
                {
                    _lastCompanyReview = report;
                    _lastCompany = report.Company.Select(c => new CompanionBattle(c.Person, report.Commander,
                        report.Region, report.EscapeRegion, report.Tick, report.Army == report.WinningArmy,
                        c.Fate == CompanionFate.Fallen, c.Fate == CompanionFate.Captured)).ToArray();
                }
                return _lastCompany;
            }
            return [];
        }
    }

    internal void AcceptCompanionRescue(int person, int captor, int price)
    {
        if (!HeroMode) return;
        _simulation.Submit(new AcceptCompanionRescueCommand
        {
            Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++,
            CharacterId = person, Captor = captor, Price = price,
        });
    }

    internal void RedeemCompanion(int person, int captor, int price)
    {
        if (!HeroMode) return;
        _simulation.Submit(new RedeemCompanionCommand
        {
            Tick = World.Tick, PlayerId = CampaignWorld.HeroPlayerId(HeroId), Sequence = _sequence++,
            CharacterId = person, Captor = captor, Price = price,
        });
    }

    private string? AfterBattleGreeting(Character other, int since)
    {
        if (other.Post != CharacterPost.Companion || other.Follows != HeroId) return null;
        var group = CompanyBattle;
        var personal = group.FirstOrDefault(p => p.Person == other.Id);
        if (personal == null || personal.Fallen) return null;
        if (personal.Captive)
        {
            // Consult this person's own history. A later ordinary hire after
            // release must not be mistaken for the exchange at the gate.
            var deeds = other.Deeds;
            for (int i = deeds.Count - 1; i > 0; i--)
            {
                var join = deeds[i];
                if (join.Kind != DeedKind.JoinedCompany) continue;
                var freed = deeds[i - 1];
                if (join.Subject != HeroId || freed.Kind != DeedKind.Freed || freed.Day != join.Day
                    || join.Day < personal.Tick / CampaignWorld.TicksPerDay || join.Day < since / CampaignWorld.TicksPerDay) break;
                string captor = FactionName(freed.Subject);
                return Loc.IsEnglish ? $"“The {captor} guards counted my last coins twice. Then you came for me.”"
                    : $"“{captor} 군사들이 내 주머니를 두 번이나 뒤졌소. 그때 그대가 와 줬지.”";
            }
            return null;
        }
        if (personal.Tick < since) return null;

        // A second battle on the same day can overtake the rescue.
        if (World.SoulOf(other.Id)?.Memories.FindLast(m => m.Other == HeroId
                && m.Kind is MemoryKind.RescuedLeader or MemoryKind.FoughtBeside)
            is { Kind: MemoryKind.RescuedLeader } aid && aid.Region == personal.Region
            && aid.Day >= personal.Tick / CampaignWorld.TicksPerDay)
            return Loc.IsEnglish ? "“I heard the guards count out my silver. I only breathed again when the rope fell.”"
                : "“군사들이 내가 낸 돈을 세는 동안 숨도 못 쉬었소. 그대 포승이 풀리고야 숨이 트였지.”";

        var lost = group.FirstOrDefault(p => p.Fallen || p.Captive && World.CharacterById(p.Person)?.Post == CharacterPost.Prisoner);
        if (lost != null)
        {
            string name = PersonName(lost.Person);
            if (lost.Fallen)
                return Loc.IsEnglish ? $"“I brought back the things {name} carried. I wish I could have brought us all home.”"
                    : $"“{name}의 유품을 챙겼소. 같이 돌아왔어야 했는데.”";
            return Loc.IsEnglish ? $"“They took {name} alive. I saw the ropes.”"
                : $"“{name}도 살아 있었소. 포승에 묶여 가는 걸 봤소.”";
        }
        string place = RegionName(personal.Region);
        if (personal.Won)
            return Loc.IsEnglish ? $"“We held our ground at {place}. I knew you'd have my back.”"
                : $"“{place}에서 등을 맡길 사람이 있어 버텼소.”";
        return Loc.IsEnglish ? $"“I lost sight of you on the way out of {place}. Then I heard your footsteps.”"
            : $"“{place}에서 물러날 때 그대를 놓친 줄 알았소. 발소리를 듣고 따라왔지.”";
    }
}
