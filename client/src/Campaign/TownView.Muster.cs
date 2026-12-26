using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private void AddWatchCall(List<DoorChoice> choices)
    {
        // Keep ordinary work and military commands accessible. A full card
        // already has the X button and Escape for leaving the conversation.
        if (choices.Count < DoorCard.MaxChoices && _townView!.WatchCall() is { } watch)
            choices.Insert(1, watch);
        if (choices.Count < DoorCard.MaxChoices)
            choices.Add(new DoorChoice(Loc.T("물러난다"), null, () => { }));
    }
}

public partial class TownView
{
    internal DoorChoice? WatchCall()
    {
        if (_run is not { Hero: { Army: < 0, Post: CharacterPost.Ruler or CharacterPost.Governor } hero } run
            || run.World.QuoteRally(hero) is not { } watch || watch.Town != _region
            || !run.CanLeadRally(watch)) return null;

        string town = run.RegionName(watch.To);
        string title = Loc.IsEnglish ? $"Lead {watch.Guards} guards · {town} road"
            : $"{town} 길목 수레 호위 · {watch.Guards}명";
        string hint = Loc.IsEnglish ? "Defend the grain cart. Decide at the milestone."
            : "구휼미를 지킨다. 길목에서 출전을 결정한다.";
        return new DoorChoice(title, null, () =>
        {
            if (!run.CanLeadRally(watch)) { DispatchChanged(); return; }
            ClerkSays(Loc.IsEnglish ? "Bring the grain home safely." : "장터에서 그 쌀을 기다립니다.");
            GameAudio.Play("bookOpen", -9f, 110);
            BeginDeparture(new TownDirections(_region, watch.To, hero.Id, town, -1, null) { Watch = watch });
        }, hint);
    }
}
