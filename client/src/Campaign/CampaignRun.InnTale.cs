using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal readonly record struct InnTale(int Encounter, int Region, int Battle, int Price, bool CanListen, bool CanTell);
    internal readonly record struct TaleResult(bool Told, bool Success, int Site, string? Place);

    // This is another way to answer the scene set aside on the road. Never roll a new encounter at the inn.
    internal InnTale? InnTaleAt(int town)
    {
        if (Hero is not { IsAlive: true } hero
            || World.EncounterOf(hero.Id) is not { Scene: 0 } active || active.Region != town
            || World.Day > active.ExpiresDay || World.EncounterList[active.Def].Id.Value != "core:encounter/roadside_inn_tales"
            || GuardCompanyAt(town, true) is not { } report)
            return null;

        var options = World.SceneOf(active).Options;
        if (options.Count != 2 || options[1].Cost != 0) return null;
        return new InnTale(active.Id, town, report.BattleId, options[0].Cost,
            World.AnswerObstacle(hero, options[0]) is null, World.AnswerObstacle(hero, options[1]) is null);
    }

    internal TaleResult? AnswerInnTale(InnTale tale, bool tell)
    {
        // A battle elsewhere can delay the command without taking the guests away.
        if (AwaitingBattle is not null || FightingElsewhere || AutoResolvingBattle is not null
            || World.PendingBattles.Count != 0 || InnTaleAt(tale.Region) != tale || !(tell ? tale.CanTell : tale.CanListen)
            || GuardCompanyAt(tale.Region, true) is not { GuardReturn: { } guard } report
            || World.EncounterOf(HeroId) is not { } active
            || _simulation.Commands.Snapshot().Any(c => c is AnswerEncounterCommand && c.PlayerId == HeroPlayer))
            return null;

        int actor = HeroId, tick = World.Tick, def = active.Def, option = tell ? 1 : 0;
        int first = _fresh.Count;
        Time.Pause();
        AnswerEncounter(option);
        if (!StepOnce()) return null;

        // A failed performance is a real answer. An absent receipt is not.
        LifeNote? reply = World.LifeNotes.LastOrDefault(n => n.Tick == tick && n.Person == actor
            && n.Kind == LifeNoteKind.Encounter && n.Def == def && n.Detail == 0
            && n.Region == tale.Region && n.Option == option);
        if (reply is null) return null;

        int site = -1;
        string? place = null;
        if (!tell && reply.Success && _fresh.Skip(first).FirstOrDefault(e => e.Kind == CampaignEventKind.SiteRumoured
            && e.Tick == tick && e.CharacterA == actor) is { } clue && (uint)clue.Value < (uint)World.Sites.Count)
        {
            site = clue.Value;
            string area = RegionName(World.Sites[site].Region);
            string name = SiteName(site);
            place = name.Contains(area, StringComparison.Ordinal) ? name : $"{area}  {name}";
        }

        string town = RegionName(tale.Region), unit = Loc.Of(Content.GetUnit(guard.Unit).Names);
        string hero = PersonName(actor), field = RegionName(report.Region);
        string line = (tell, reply.Success, place) switch
        {
            (true, true, _) => Loc.F("{0} 주막에서 {1} 장수가 {2} 전투 이야기를 풀자 {3} 곁으로 손님들이 모여들었다.", town, hero, field, unit),
            (true, false, _) => Loc.F("{0} 주막 손님들은 {1} 장수의 {2} 이야기를 믿지 않았다. {3} 한 명이 일어나 그날을 증언했다.", town, hero, field, unit),
            (_, _, not null) => Loc.F("{0} 주막에서 {1} 장수가 {2} 함께 이야기꾼에게 한 잔을 샀다. {3}에 관한 소문을 들었다.", town, hero, PeopleText.With(unit), place),
            _ => Loc.F("{0} 주막에서 {1} 장수가 {2} 함께 이야기꾼에게 한 잔을 샀다. 새로 들은 소문은 없었다.", town, hero, PeopleText.With(unit)),
        };
        Chronicle.Add(tick, line, ChronicleTopic.People, ChronicleWeight.Normal, ours: true,
            key: $"inn-tale:{tale.Battle}:{tale.Encounter}", region: tale.Region, namedPeople: [actor]);
        return new TaleResult(tell, reply.Success, site, place);
    }
}
