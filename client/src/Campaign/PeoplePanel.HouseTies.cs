using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class PeoplePanel
{
    private (int Actor, int HouseA, int HouseB)? _choosingHouseRepresentative;

    private void BuildHouseTies(CampaignRun run, Character person)
    {
        CampaignWorld world = run.World;
        HouseTieRecord[] records = world.HouseTiesOf(person).ToArray();
        HousePeaceRecord[] peace = world.HousePeaceOf(person).ToArray();
        if (records.Length == 0 && peace.Length == 0)
            return;

        Button toggle = Widgets.Button(_houseTiesOpen ? Loc.T("가문 사이의 인연 접기")
            : Loc.F("가문 사이의 인연 {0}건", records.Length + peace.Length), Vector2.Zero, Vector2.Zero, small: true, padding: 4);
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

        var meetings = new List<(HouseConnection Tie, Character Person, string Kind)>();
        if (run.Actor?.Id == person.Id && run.InFields?.Invoke() != true && run.StationaryTownOf(person) >= 0)
        {
            foreach (Character other in world.People)
            {
                // Expiring truces already have a dedicated section with deadlines and travel leads.
                if (LocalHouseMeeting(run, person, other) is { Kind: not "house_truce_review" } meeting)
                    meetings.Add((meeting.Tie, other, meeting.Kind));
            }
        }

        var localMeetings = meetings.ToLookup(meeting => (meeting.Tie.HouseA, meeting.Tie.HouseB));
        var leads = run.HouseVisitLeads(person).ToLookup(lead => (lead.Tie.HouseA, lead.Tie.HouseB));
        foreach (HouseTieRecord record in records
            .OrderByDescending(entry => localMeetings.Contains((entry.Connection.HouseA, entry.Connection.HouseB)))
            .ThenByDescending(entry => leads.Contains((entry.Connection.HouseA, entry.Connection.HouseB)))
            .ThenByDescending(entry => entry.TruceEnd > 0 || entry.PactEnd > 0)
            .ThenByDescending(entry => Math.Abs(entry.Connection.Regard))
            .ThenBy(entry => entry.OtherHouse))
        {
            HouseConnection tie = record.Connection;
            string house = world.HouseById(record.OtherHouse)?.Shown() ?? Loc.T("이름 모를 가문");
            VBoxContainer card = FamilyCard(_rows, "well", 6);
            card.AddChild(FamilyLabel(tie.Regard < 0 ? Loc.F("{0} 가문과의 원한", house) : Loc.F("{0} 가문과의 은혜", house),
                TextStyle.Body, tie.Regard < 0 ? UiPalette.Cream : UiPalette.Jade));

            card.AddChild(FamilyLabel(HouseLineText(record.Branch), TextStyle.Small, UiPalette.CreamLo));
            card.AddChild(FamilyLabel(Loc.F("{0} {1} 사이에서 시작된 인연이다.",
                PeopleText.With(run.PersonName(tie.WitnessA)), run.PersonName(tie.WitnessB)),
                TextStyle.Small, UiPalette.CreamLo));

            if (tie.Memorial is { } memorial)
                card.AddChild(FamilyLabel(run.HouseMemorialLine(memorial), TextStyle.Small, UiPalette.CreamLo));

            string status = record.TruceEnd > 0
                ? Loc.F("휴전 {0}일 남음", record.TruceEnd - world.Day)
                : record.PactEnd > 0 ? Loc.F("협력 약속 {0}일 남음", record.PactEnd - world.Day)
                : tie.Regard < 0 ? Loc.T("지금의 원한은 아직 풀리지 않았다.") : Loc.T("두 가문에 옛 은혜가 남아 있다.");
            card.AddChild(FamilyLabel(status, TextStyle.Small, UiPalette.CreamLo));
            if (world.RecentHouseMediation(person, tie) is { } memory)
                card.AddChild(FamilyLabel(Loc.F("{0}에 {1} 앞에서 {2}의 이야기를 들었다.",
                    run.DayText(memory.Day), run.PersonName(memory.Value), run.PersonName(memory.Other)),
                    TextStyle.Small, UiPalette.GoldHi));

            if (world.HouseDiscussionResume(tie) is > 0 and var reopen)
                card.AddChild(FamilyLabel(run.HouseDiscussionWait(reopen), TextStyle.Small, UiPalette.CreamLo));

            var key = (tie.HouseA, tie.HouseB);
            int head = world.HouseById(record.OtherHouse)?.Head ?? -1;
            var local = localMeetings[key].OrderByDescending(meeting => meeting.Person.Id == head)
                .ThenBy(meeting => meeting.Person.Id).ToArray();
            var remote = leads[key];
            int total = local.Length + remote.Count();
            if (total > 1)
            {
                if (!AddHouseRepresentativeChoice(run, person, tie, card, total))
                    continue;
                if (local.Length > 0)
                    card.AddChild(FamilyLabel(Loc.T("지금 이 고을에서 만날 수 있다"), TextStyle.Small, UiPalette.Jade));
            }

            foreach (var meeting in local)
                AddLocalHouseMeeting(run, person, tie, card, meeting.Person, meeting.Kind, total > 1, meeting.Person.Id == head);
            if (local.Length > 0 && remote.Any())
                card.AddChild(FamilyLabel(Loc.T("다른 고을에서 소식이 들려왔다"), TextStyle.Small, UiPalette.GoldHi));

            foreach (var lead in remote)
                AddHouseVisitLead(run, person, card, lead);
        }

        foreach (HousePeaceRecord record in peace.OrderByDescending(item => item.Peace.Day))
        {
            HousePeace agreement = record.Peace;
            string house = world.HouseById(record.OtherHouse)?.Shown() ?? Loc.T("이름 모를 가문");
            VBoxContainer card = FamilyCard(_rows, "well", 6);
            card.Name = $"HousePeace{agreement.HouseA}_{agreement.HouseB}";
            card.AddChild(FamilyLabel(Loc.F("{0} 가문과 맺은 화해", house), TextStyle.Body, UiPalette.Jade));
            card.AddChild(FamilyLabel(HouseLineText(record.Branch), TextStyle.Small, UiPalette.CreamLo));
            card.AddChild(FamilyLabel(Loc.F("{0}에 {1}에서 {2} {3} 화해했다.",
                run.DayText(agreement.Day), run.RegionName(agreement.Region),
                PeopleText.With(run.PersonName(agreement.DelegateA)), PeopleText.Subject(run.PersonName(agreement.DelegateB))),
                TextStyle.Small, UiPalette.CreamLo));
            if (agreement.DelegateA != agreement.WitnessA && agreement.DelegateA != agreement.WitnessB
                || agreement.DelegateB != agreement.WitnessA && agreement.DelegateB != agreement.WitnessB)
            {
                card.AddChild(FamilyLabel(Loc.F("원한은 {0} {1} 사이에서 시작됐다.",
                    PeopleText.With(run.PersonName(agreement.WitnessA)), run.PersonName(agreement.WitnessB)),
                    TextStyle.Small, UiPalette.CreamLo));
            }
            if (record.FeudReturned)
                card.AddChild(FamilyLabel(Loc.T("새 원한이 생겼다. 예전 화해는 다음 회담의 실마리가 될 수 있다."),
                    TextStyle.Small, UiPalette.GoldHi));
        }
    }

    private static string HouseLineText(HouseTieBranch branch) => branch switch
    {
        HouseTieBranch.Mother => Loc.T("어머니의 가문에서 이어진 인연"),
        HouseTieBranch.Father => Loc.T("아버지의 가문에서 이어진 인연"),
        HouseTieBranch.BothParents => Loc.T("부모의 가문에서 이어진 인연"),
        HouseTieBranch.Grandparent => Loc.T("조부모 쪽 가문에서 이어진 인연"),
        _ => Loc.T("내 가문에 남은 인연"),
    };

    private bool AddHouseRepresentativeChoice(CampaignRun run, Character actor, HouseConnection tie, VBoxContainer card, int total)
    {
        var key = (actor.Id, tie.HouseA, tie.HouseB);
        bool open = _choosingHouseRepresentative == key;
        Button choose = HotkeyButtons.Make(open ? Loc.T("만날 사람 접기") : Loc.F("만날 사람 고르기 ({0}명)", total), "scroll");
        string rowName = $"ChooseHouseRepresentative{tie.HouseA}_{tie.HouseB}";
        choose.Name = rowName;
        choose.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        choose.Pressed += () =>
        {
            if (_run != run || !BookOpen || _page != FamilyPage)
                return;
            _choosingHouseRepresentative = open ? null : key;
            Rebuild();
            _ = RevealFamilyRow(_rows?.FindChild(rowName, recursive: true, owned: false) as Control);
        };
        card.AddChild(choose);
        return open;
    }

    private void AddLocalHouseMeeting(CampaignRun run, Character person, HouseConnection tie, VBoxContainer card,
        Character other, string kind, bool showContext, bool houseHead)
    {
        if (showContext)
        {
            int regard = other.RelationWith(person.Id);
            string role = houseHead ? Loc.T("가주") : PeopleText.Post(other.Post);
            string context = regard >= 20 ? Loc.F("{0}, 당신에게 우호적이다", role)
                : regard <= -20 ? Loc.F("{0}, 당신을 경계한다", role) : role;
            card.AddChild(FamilyLabel(context, TextStyle.Small, UiPalette.CreamLo));
        }

        string name = other.Shown();
        string label = kind switch
        {
            "house_crown" => Loc.F("{0}에게 동맹을 제안하기", name),
            "house_memorial" => Loc.F("{0}에게 빠진 이름 이야기하기", name),
            "house_feud" when run.World.RecentHouseMediation(person, tie, other.Id) is not null => Loc.F("{0} 지난 회담 이어가기", PeopleText.With(name)),
            "house_feud" when run.World.EarlierHouseMediationBetween(person, other, tie) is { Inherited: true } =>
                Loc.F("{0} 집안 어른들이 남긴 회담 이어가기", PeopleText.With(name)),
            "house_feud" => Loc.F("{0}에게 옛 원한을 꺼내기", name),
            "house_feud_mediation" => Loc.F("{0}에게 중재를 제안하기", name),
            "house_aid" => Loc.F("{0}에게 도움을 건네기", name),
            "house_pact_review" => Loc.F("{0}에게 협력 약속을 다시 의논하기", name),
            _ => Loc.F("{0}에게 옛 은혜를 꺼내기", name),
        };
        Button button = HotkeyButtons.Make(label, "scroll");
        button.Name = $"DiscussHouseTie{other.Id}";
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        button.Pressed += () =>
        {
            if (_run != run || !BookOpen || _page != FamilyPage)
                return;
            if (LocalHouseMeeting(run, person, other) is not { } current
                || current.Kind != kind || current.Tie.HouseA != tie.HouseA || current.Tie.HouseB != tie.HouseB)
            {
                Rebuild();
                return;
            }

            Close();
            HouseTieTalkRequested?.Invoke(other.Id);
        };
        card.AddChild(button);
    }

    private void AddHouseVisitLead(CampaignRun run, Character actor, VBoxContainer card, CampaignRun.HouseVisitLead lead)
    {
        string name = run.PersonName(lead.Person);
        string town = run.RegionName(lead.Trail.Region);
        string reason = lead.Topic switch
        {
            "house_crown" => Loc.F("{0}에게 동맹을 제안하러 가기", name),
            "house_memorial" => Loc.F("{0}에게 위령에서 빠진 이름을 이야기하러 가기", name),
            "house_feud" when run.World.RecentHouseMediation(actor, lead.Tie, lead.Person) is not null => Loc.F("{0} 다시 이야기하러 가기", PeopleText.With(name)),
            "house_feud" when run.World.CharacterById(lead.Person) is { } other
                && run.World.EarlierHouseMediationBetween(actor, other, lead.Tie) is { Inherited: true } =>
                Loc.F("{0} 집안 어른들이 남긴 회담 이어가기", PeopleText.With(name)),
            "house_feud" => Loc.F("{0}에게 옛 원한을 이야기하러 가기", name),
            "house_pact_review" => Loc.F("{0}에게 협력 약속을 의논하러 가기", name),
            _ => Loc.F("{0}에게 옛 은혜를 이야기하러 가기", name),
        };
        card.AddChild(FamilyLabel(reason, TextStyle.Small, UiPalette.GoldHi));
        string clue = run.PersonTrailText(lead.Trail);
        string? date = lead.Reopens > 0 ? Loc.F("정식 회담은 {0}부터 다시 열 수 있다.", run.DayText(lead.Reopens)) : null;
        card.AddChild(FamilyLabel(clue, TextStyle.Small, UiPalette.CreamLo));
        if (date is not null)
            card.AddChild(FamilyLabel(date, TextStyle.Small, UiPalette.CreamLo));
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
                && current.Topic == lead.Topic && current.Trail == lead.Trail && current.Reopens == lead.Reopens
                && current.Tie.HouseA == lead.Tie.HouseA && current.Tie.HouseB == lead.Tie.HouseB);
            string roadReason = date is null ? $"{reason}\n{clue}" : $"{reason}\n{clue}\n{date}";
            if (!stillOffered || !OpenRoadDestination(run, lead.Trail.Region, reason: roadReason))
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
