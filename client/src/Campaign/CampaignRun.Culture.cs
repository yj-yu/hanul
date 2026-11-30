using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The culture commands and words of a campaign run: taking up and letting go traditions, new ages and accepted cultures.</summary>
public sealed partial class CampaignRun
{
    public void AdoptTradition(ContentId tradition) =>
        _simulation.Submit(new AdoptTraditionCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Tradition = tradition });

    public void DropTradition(ContentId tradition) =>
        _simulation.Submit(new DropTraditionCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Tradition = tradition });

    public string TraditionName(int tradition) =>
        tradition >= 0 && tradition < World.TraditionList.Count ? World.TraditionList[tradition].Names.Local() : "?";

    private string CultureNameAt(int index)
    {
        ContentId culture = World.CultureAt(index);
        foreach (Culture c in World.Content.Cultures)
        {
            if (c.Id == culture)
            {
                return c.Names.Local();
            }
        }

        return "?";
    }

    /// <summary>The culture events of other courts stay out of the chronicle.</summary>
    private bool QuietCultureEvent(CampaignEvent e) =>
        e.Kind is CampaignEventKind.TraditionAdopted or CampaignEventKind.TraditionDropped or CampaignEventKind.AgeReached or CampaignEventKind.CultureAccepted
        && e.Faction != ViewFaction;

    private string? DescribeCulture(CampaignEvent e, string when)
    {
        string court = FactionName(e.Faction);
        string who = e.CharacterA >= 0 ? PersonName(e.CharacterA) : court;
        return e.Kind switch
        {
            CampaignEventKind.TraditionAdopted => Loc.F("{0} ❖ {1} 전통 {2} 받아들였다 (명성 -{3})", when, PeopleText.Subject(who), PeopleText.Object(TraditionName(e.Value)), e.Amount),
            CampaignEventKind.TraditionDropped => Loc.F("{0} {1} 전통 {2} 내려놓았다", when, PeopleText.Subject(court), PeopleText.Object(TraditionName(e.Value))),
            CampaignEventKind.AgeReached => Loc.F("{0} ❖ {1} {2}에 들어섰다 · 전통 자리가 늘었다", when, PeopleText.Subject(court),
                e.Value >= 0 && e.Value < World.AgeList.Count ? World.AgeList[e.Value].Names.Local() : "?"),
            CampaignEventKind.CultureAccepted => Loc.F("{0} {1} {2} 사람들을 한 식구로 받아들였다", when, PeopleText.Subject(court), CultureNameAt(e.Value)),
            _ => null,
        };
    }
}
