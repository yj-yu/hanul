using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    public void TeachChildhood(int child, int stage, ChildhoodResponse response) =>
        _simulation.Submit(new ChildhoodLessonCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Child = child, Stage = stage, Response = response,
        });

    private string? DescribeChildhood(CampaignEvent e, string when) => e.Kind switch
    {
        CampaignEventKind.ChildhoodWitnessed when e.Value == (int)ChildhoodExample.WaterJourney =>
            Loc.F("{0} {1} {2}에서 부모에게 물길을 건넌 이야기를 들었다.",
                when, PeopleText.Subject(PersonName(e.CharacterB)), RegionName(e.Region)),
        CampaignEventKind.ChildhoodWitnessed => Loc.F("{0} {1} {2}에서 부모가 하는 일을 지켜봤다. {3}.",
            when, PeopleText.Subject(PersonName(e.CharacterB)), RegionName(e.Region), PeoplePanel.ExampleName((ChildhoodExample)e.Value)),
        CampaignEventKind.ChildhoodDiscussed => Loc.F("{0} {1} {2} 그날 본 일을 되짚었다",
            when, PeopleText.Subject(PersonName(e.CharacterA)), PeopleText.With(PersonName(e.CharacterB))),
        CampaignEventKind.ChildhoodApplied => Loc.F("{0} {1} 성년이 되어 {2}에서의 가르침을 기억했다",
            when, PeopleText.Subject(PersonName(e.CharacterB)), RegionName(e.Region)),
        _ => null,
    };
}
