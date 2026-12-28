using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

internal sealed record StreetNews(LifeNote Rumor, string Words, int Destination, int Speaker = -1);

public sealed partial class CampaignRun
{
    private SavedStreetNews? _heardInStreet;
    private SavedStreetNews? CurrentStreetNews => _heardInStreet is { } heard && heard.Hero == HeroId
        && World.Tick - heard.Tick is >= 0 and < CampaignWorld.TicksPerDay ? heard : null;

    internal void RememberNews(int speaker, StreetNews news)
    {
        ForgetNewsLeg();
        var n = news.Rumor;
        _heardInStreet = new SavedStreetNews(n.Tick, n.Person, speaker, (RumorKind)n.Def, n.Region,
            n.Other, n.Detail, n.Detail2);
    }

    // Never turn a place name in free text into a travel order.
    internal StreetNews? NewsFrom(int speaker)
    {
        if (CurrentStreetNews is not { } tip || tip.Speaker != speaker || tip.Kind == RumorKind.War) return null;
        return NewsReport(tip);
    }

    // Reopening a conversation and walking up to its speaker should agree.
    // Another question can share the tick with a news report while paused.
    internal string? RecalledStreetNews(SavedConversationTurn last)
    {
        if (last.Actor != HeroId || last.Answer is not { Length: > 0 } || NewsFrom(last.Person) is not { } news
            || last.Tick != news.Rumor.Tick + 1) return null;
        var ask = World.InteractionList.FirstOrDefault(def => def.Id.Value == "core:interaction/ask_rumors");
        if (ask == null || last.Question != ask.Names.Ko && last.Question != ask.Names.En) return null;
        // A local witness can also give directions to a named traveller. Only
        // replay the original question if its saved answer matches that report.
        if ((RumorKind)news.Rumor.Def == RumorKind.Talent)
        {
            if (World.CharacterById(news.Rumor.Other) is not { } talent
                || last.Answer != TalentReport(talent, news.Destination, last.Question == ask.Names.En)) return null;
            string place = RegionName(news.Destination);
            return Loc.IsEnglish
                ? $"When I heard, {talent.Shown()} was staying in {place} and had yet to choose a lord."
                : $"제가 듣기론 그때 {PeopleText.Subject(talent.Shown())} {place}에 머물렀대요. 아직 주군을 정하기 전이었죠.";
        }
        return DescribeNews(news.Rumor)?.Words;
    }

    private string TalentReport(Character talent, int region, bool english)
    {
        var place = World.RegionData(region).Names;
        return english
            ? $"{NameRoman.Person(talent)} is in {place.En}. They haven't sworn to a lord yet."
            : $"{place.Ko}에 {talent.Name}{PeopleText.Josa(talent.Name, "이", "가")} 머문대요. 아직 주군을 정하지 않았대요.";
    }

    // A confirmed crossing can take longer than a day. Recheck the original
    // observation without allowing old conversations to start a fresh route.
    private StreetNews? NewsReport(SavedStreetNews tip)
    {
        var note = new LifeNote(tip.Tick, tip.Hero, LifeNoteKind.Rumor, (int)tip.Kind, true,
            Other: tip.Other, Region: tip.Region, Detail: tip.Detail, Detail2: tip.Detail2);
        var news = new StreetNews(note, "", tip.Region, tip.Speaker);
        return StillNews(news) ? news : null;
    }

    internal StreetNews? HeardNews(LifeNote interaction)
    {
        if (interaction is not { Kind: LifeNoteKind.Interaction, Success: true }
            || interaction.Person != HeroId || (uint)interaction.Def >= World.InteractionList.Count
            || World.InteractionList[interaction.Def].Id.Value != "core:interaction/ask_rumors") return null;

        // HearRumor writes its own note just before PerformInteraction closes
        // the exchange. Never borrow an older tip, even one from this tick.
        var notes = World.LifeNotes;
        for (int i = notes.Count - 1; i > 0 && notes[i].Tick >= interaction.Tick; i--)
        {
            if (!ReferenceEquals(notes[i], interaction)) continue;
            var tip = notes[i - 1];
            if (tip is not { Kind: LifeNoteKind.Rumor, Success: true }
                || tip.Person != interaction.Person || tip.Tick != interaction.Tick
                || (uint)tip.Region >= World.RegionCount) return null;

            return DescribeNews(tip);
        }
        return null;
    }

    internal StreetNews? DescribeNews(LifeNote tip)
    {
        bool en = Loc.IsEnglish;
        string place = RegionName(tip.Region);
        string? words = (RumorKind)tip.Def switch
        {
            RumorKind.Talent when World.CharacterById(tip.Other) is { } talent => TalentReport(talent, tip.Region, en),
            RumorKind.Outlaws when World.CharacterById(tip.Other) is { } chief => en
                ? $"{chief.Shown()}'s band was spotted in {place}. Watch the road."
                : $"{place}에 도적 두목 {PeopleText.Subject(chief.Shown())} 나타났대요. 길 조심해요.",
            RumorKind.Outlaws => en
                ? $"Bandits were spotted in {place}. Watch the road."
                : $"{place}에 도적 떼가 나타났대요. 길 조심해요.",
            RumorKind.Treasure when World.ItemById(tip.Detail) is { } item => en
                ? $"No one has claimed {LifeText.ItemName(World, item.Def)} in {place} yet."
                : $"{place} 어딘가에 {PeopleText.Subject(LifeText.ItemName(World, item.Def))} 주인 없이 놓여 있대요.",
            RumorKind.Cache => en
                ? $"There's treasure buried in {place}. Try the hills or the fields."
                : $"{place}에 보물을 묻어 뒀대요. 산이나 들판을 뒤져 봐요.",
            RumorKind.Hardship when (uint)tip.Detail < World.HardshipList.Count =>
                NewsFromTown(place, tip.Detail),
            RumorKind.Wealth => en
                ? $"{place} brings in {tip.Detail} silver a day. The richest place around."
                : $"이 근방에선 {PeopleText.Subject(place)} 제일 부유하대요. 하루에 은 {tip.Detail}냥을 거둔다지요.",
            RumorKind.War => en
                ? $"{FactionName(tip.Detail)} and {FactionName(tip.Detail2)} are at war."
                : $"{PeopleText.With(FactionName(tip.Detail))} {PeopleText.Subject(FactionName(tip.Detail2))} 전쟁 중이래요.",
            _ => null,
        };
        // For a war Region is merely the place where we heard about it.
        return words == null ? null : new StreetNews(tip, words, (RumorKind)tip.Def == RumorKind.War ? -1 : tip.Region);
    }

    private string NewsFromTown(string place, int detail)
    {
        // The same list includes good years, fairs and the return of peace.
        // Quote the first thing a traveller could actually see there.
        var eventDef = World.HardshipList[detail];
        string report = eventDef.Text?.Local() ?? eventDef.Names.Local();
        int end = report.IndexOfAny(['.', ';']);
        if (end > 0) report = report[..end];
        if (Loc.IsEnglish)
            return eventDef.Boon ? $"Good news from {place}! {report}." : $"Bad news from {place}. {report}.";
        string line = report.EndsWith('다') ? report[..^1] + "대요" : eventDef.Names.Local() + " 소식이래요";
        return $"{place} 소식 들었어요? {line}.";
    }

    // Keep the name and place the speaker gave. An old tip must never
    // silently redirect the traveller to a moving target's new location.
    internal bool StillNews(StreetNews news)
    {
        var tip = news.Rumor;
        int at = news.Destination;
        if ((uint)at >= World.RegionCount || tip.Region != at || tip.Person != HeroId
            || Hero is not { IsAlive: true } || tip.Tick > World.Tick) return false;

        return (RumorKind)tip.Def switch
        {
            // The player can follow a person's last reported stop. Arrival
            // is when they can find out whether the person is still there.
            RumorKind.Talent => tip.Other != HeroId && World.CharacterById(tip.Other) != null && World.HasTown(at),
            RumorKind.Outlaws => World.ArmyById(tip.Detail) is { Outlaw: true, IsAlive: true } band
                && band.Node == at && band.General == tip.Other,
            RumorKind.Treasure => World.ItemById(tip.Detail) is { Owner: < 0 } item && item.Region == at,
            RumorKind.Cache => World.LifeOf(HeroId)?.CacheRegion == at,
            RumorKind.Hardship => World.Suffers(at, tip.Detail),
            RumorKind.Wealth => World.RegionIncome(at) == tip.Detail,
            _ => false,
        };
    }
}
