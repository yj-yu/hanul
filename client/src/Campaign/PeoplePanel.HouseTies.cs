using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class PeoplePanel
{
    private void BuildHouseTies(CampaignRun run, Character person)
    {
        CampaignWorld world = run.World;
        HouseTieRecord[] records = world.HouseTiesOf(person).ToArray();
        if (records.Length == 0)
            return;

        Button toggle = Widgets.Button(_houseTiesOpen ? Loc.T("가문의 은혜와 원한 접기")
            : Loc.F("가문의 은혜와 원한 {0}건", records.Length), Vector2.Zero, Vector2.Zero, small: true, padding: 4);
        toggle.Name = "HouseTies";
        toggle.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        toggle.Pressed += () =>
        {
            _houseTiesOpen = !_houseTiesOpen;
            Rebuild();
            _ = RevealFamilyRow(_rows?.GetNodeOrNull<Control>("HouseTies"));
        };
        _rows!.AddChild(toggle);
        if (!_houseTiesOpen)
            return;

        var meetings = new Dictionary<(int, int), (Character Person, string Kind)>();
        if (run.Actor?.Id == person.Id && run.InFields?.Invoke() != true && run.StationaryTownOf(person) >= 0)
        {
            foreach (Character other in world.People)
            {
                // Expiring truces already have a dedicated section with deadlines and travel leads.
                if (LocalHouseMeeting(run, person, other) is { Kind: not "house_truce_review" } meeting)
                    meetings.TryAdd((meeting.Tie.HouseA, meeting.Tie.HouseB), (other, meeting.Kind));
            }
        }

        var leads = run.HouseVisitLeads(person).ToDictionary(lead => (lead.Tie.HouseA, lead.Tie.HouseB));
        foreach (HouseTieRecord record in records
            .OrderByDescending(entry => meetings.ContainsKey((entry.Connection.HouseA, entry.Connection.HouseB)))
            .ThenByDescending(entry => leads.ContainsKey((entry.Connection.HouseA, entry.Connection.HouseB)))
            .ThenByDescending(entry => entry.TruceEnd > 0 || entry.PactEnd > 0)
            .ThenByDescending(entry => Math.Abs(entry.Connection.Regard))
            .ThenBy(entry => entry.OtherHouse))
        {
            HouseConnection tie = record.Connection;
            string house = world.HouseById(record.OtherHouse)?.Shown() ?? Loc.T("이름 모를 가문");
            VBoxContainer card = FamilyCard(_rows, "well", 6);
            card.AddChild(FamilyLabel(tie.Regard < 0 ? Loc.F("{0} 가문과의 원한", house) : Loc.F("{0} 가문과의 은혜", house),
                TextStyle.Body, tie.Regard < 0 ? UiPalette.Cream : UiPalette.Jade));

            string link = record.Branch switch
            {
                HouseTieBranch.Mother => Loc.T("어머니의 가문에서 이어진 인연"),
                HouseTieBranch.Father => Loc.T("아버지의 가문에서 이어진 인연"),
                HouseTieBranch.BothParents => Loc.T("부모의 가문에서 이어진 인연"),
                _ => Loc.T("내 가문에 남은 인연"),
            };
            card.AddChild(FamilyLabel(link, TextStyle.Small, UiPalette.CreamLo));
            card.AddChild(FamilyLabel(Loc.F("{0} {1} 사이에서 시작된 인연이다.",
                PeopleText.With(run.PersonName(tie.WitnessA)), run.PersonName(tie.WitnessB)),
                TextStyle.Small, UiPalette.CreamLo));

            if (tie.Memorial is { } memorial)
                card.AddChild(FamilyLabel(run.HouseMemorialLine(memorial), TextStyle.Small, UiPalette.CreamLo));

            string status = record.TruceEnd > 0
                ? Loc.F("휴전 {0}일 남음", record.TruceEnd - world.Day)
                : record.PactEnd > 0 ? Loc.F("협력 약속 {0}일 남음", record.PactEnd - world.Day)
                : tie.Regard < 0 ? Loc.T("가문 사이에 아직 화해가 이루어지지 않았다.") : Loc.T("두 가문에 옛 은혜가 남아 있다.");
            card.AddChild(FamilyLabel(status, TextStyle.Small, UiPalette.CreamLo));
            if (world.HouseDiscussionResume(tie) is > 0 and var reopen)
                card.AddChild(FamilyLabel(run.HouseDiscussionWait(reopen), TextStyle.Small, UiPalette.CreamLo));

            if (!meetings.TryGetValue((tie.HouseA, tie.HouseB), out var local))
            {
                if (leads.TryGetValue((tie.HouseA, tie.HouseB), out var lead))
                    AddHouseVisitLead(run, person, card, lead);
                continue;
            }
            string name = local.Person.Shown();
            string label = local.Kind switch
            {
                "house_crown" => Loc.F("{0}에게 동맹을 제안하기", name),
                "house_memorial" => Loc.F("{0}에게 빠진 이름 이야기하기", name),
                "house_feud" => Loc.F("{0}에게 옛 원한을 꺼내기", name),
                "house_aid" => Loc.F("{0}에게 도움을 건네기", name),
                "house_pact_review" => Loc.F("{0}에게 협력 약속을 다시 의논하기", name),
                _ => Loc.F("{0}에게 옛 은혜를 꺼내기", name),
            };
            Button button = HotkeyButtons.Make(label, "scroll");
            button.Name = $"DiscussHouseTie{local.Person.Id}";
            button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            button.Pressed += () =>
            {
                if (_run != run || !BookOpen || _page != FamilyPage)
                    return;
                if (LocalHouseMeeting(run, person, local.Person) is not { } current
                    || current.Kind != local.Kind || current.Tie.HouseA != tie.HouseA || current.Tie.HouseB != tie.HouseB)
                {
                    Rebuild();
                    return;
                }

                Close();
                HouseTieTalkRequested?.Invoke(local.Person.Id);
            };
            card.AddChild(button);
        }
    }

    private void AddHouseVisitLead(CampaignRun run, Character actor, VBoxContainer card, CampaignRun.HouseVisitLead lead)
    {
        string name = run.PersonName(lead.Person);
        string town = run.RegionName(lead.Trail.Region);
        string reason = lead.Topic switch
        {
            "house_crown" => Loc.F("{0}에게 동맹을 제안하러 가기", name),
            "house_memorial" => Loc.F("{0}에게 위령에서 빠진 이름을 이야기하러 가기", name),
            "house_feud" => Loc.F("{0}에게 옛 원한을 이야기하러 가기", name),
            "house_pact_review" => Loc.F("{0}에게 협력 약속을 의논하러 가기", name),
            _ => Loc.F("{0}에게 옛 은혜를 이야기하러 가기", name),
        };
        card.AddChild(FamilyLabel(reason, TextStyle.Small, UiPalette.GoldHi));
        string clue = FamilyTrailText(run, lead.Trail);
        card.AddChild(FamilyLabel(clue, TextStyle.Small, UiPalette.CreamLo));
        card.AddChild(FamilyLabel(Loc.F("예상 이동 {0}, 그곳에 아직 있는지는 알 수 없다.",
            TimeText.Duration(lead.TravelTicks)), TextStyle.Small, UiPalette.CreamLo));

        Button button = HotkeyButtons.Make(Loc.F("{0}까지 가는 길 보기", town), "map");
        button.Name = $"SeekHouseMeeting{lead.Person}";
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        button.Pressed += () =>
        {
            if (_run != run || !BookOpen || _page != FamilyPage)
                return;

            bool stillOffered = run.HouseVisitLeads(actor).Any(current => current.Person == lead.Person
                && current.Topic == lead.Topic && current.Trail == lead.Trail
                && current.Tie.HouseA == lead.Tie.HouseA && current.Tie.HouseB == lead.Tie.HouseB);
            if (!stillOffered || !OpenRoadDestination(run, lead.Trail.Region, reason: $"{reason}\n{clue}"))
                Rebuild();
        };
        card.AddChild(button);
    }

    private static (HouseConnection Tie, string Kind)? LocalHouseMeeting(CampaignRun run, Character person, Character other)
    {
        int here = run.StationaryTownOf(person);
        if (person.Id == other.Id || !person.IsAlive || !other.IsAlive || run.Actor?.Id != person.Id
            || run.InFields?.Invoke() == true || here < 0
            || run.StationaryTownOf(other) != here)
            return null;

        return run.World.HouseMeetingWith(person, other);
    }
}
