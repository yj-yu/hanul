using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class DojoScreen
{
    private static readonly Ability[] TrainableAbilities = Enum.GetValues<Ability>();
    private bool _findingSchools;
    private Ability _roadAbility;
    private DojoRoadSelection? _firstJourney;
    private Button _roadSchools = null!;

    internal event Func<int, DojoDef, bool>? RoadRequested;

    private void AddRoadSchoolControls()
    {
        _roadSchools = HotkeyButtons.Make(Loc.T("다른 고을에서 배우기"), "map", "G");
        _roadSchools.Position = new Vector2(323, 8);
        _roadSchools.Size = new Vector2(165, 16);
        _roadSchools.Pressed += ToggleRoadSchools;
        AddChild(_roadSchools);
    }

    private void SetRoadSchoolControls()
    {
        _roadSchools.Text = _findingSchools ? Loc.T("이 고을 도장 보기") : Loc.T("다른 고을에서 배우기");
        _enrol.Visible = _challenge.Visible = !_findingSchools;
    }

    private void ToggleRoadSchools()
    {
        _findingSchools = !_findingSchools;
        if (_findingSchools && _halls.Length > 0 && _run is { } run)
        {
            _roadAbility = CampaignWorld.DojoAbility(run.World.DojoDefs[_halls[_selected]]);
        }
        DrawHalls();
        DrawSelection();
    }

    private void DrawRoadSchools()
    {
        Clear(_detail);
        _firstJourney = null;
        if (_run is not { Hero: { } hero } run)
        {
            return;
        }
        CampaignWorld world = run.World;
        var filters = new HFlowContainer();
        filters.AddThemeConstantOverride("h_separation", 3);
        filters.AddThemeConstantOverride("v_separation", 3);
        _detail.AddChild(filters);
        foreach (Ability ability in TrainableAbilities)
        {
            Button filter = Widgets.Button(PeopleText.Ability(ability), Vector2.Zero, Vector2.Zero,
                primary: ability == _roadAbility, small: true);
            filter.CustomMinimumSize = new Vector2(0, 17);
            filter.Pressed += () => PickRoadAbility(ability);
            filters.AddChild(filter);
        }

        IReadOnlyList<DojoJourney> schools = world.DojosByRoad(hero, _roadAbility);
        if (schools.Count == 0)
        {
            AddLine(_detail, Loc.F("알려진 길에 {0} 수련을 받을 다른 도장이 없다.", PeopleText.Ability(_roadAbility)),
                TextStyle.Body, UiPalette.Muted);
            return;
        }
        _firstJourney = new DojoRoadSelection(hero.Id, _roadAbility, schools[0]);
        foreach (DojoJourney school in schools)
        {
            DojoDef hall = world.DojoDefs[school.Dojo];
            var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            card.AddThemeStyleboxOverride("panel", UiKit.Box("well", 4));
            _detail.AddChild(card);
            var rows = new VBoxContainer();
            rows.AddThemeConstantOverride("separation", 2);
            card.AddChild(rows);
            AddLine(rows, Loc.F("{0}, {1}", run.RegionName(school.Region), hall.Names.Local()), TextStyle.Body, UiPalette.GoldHi);
            string terms = Loc.F("이동 약 {0}시간, 수련 {1}일, 은 {2}", school.TravelHours,
                CampaignWorld.DojoDays(hero, hall), CampaignWorld.DojoFee(hero, hall));
            int abilityGain = CampaignWorld.DojoGain(hero, hall);
            if (abilityGain > 0)
                terms += ", " + Loc.F("{0} +{1}", PeopleText.Ability(CampaignWorld.DojoAbility(hall)), abilityGain);
            AddLine(rows, terms, TextStyle.Small, UiPalette.Cream);
            if (CurriculumText(world, hero, hall) is { } curriculum)
                AddLine(rows, curriculum, TextStyle.Small, UiPalette.Jade);
            Button route = HotkeyButtons.Make(Loc.T("수련하러 가는 길"), "map");
            route.FocusMode = FocusModeEnum.All;
            route.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            var selection = new DojoRoadSelection(hero.Id, _roadAbility, school);
            route.Pressed += () => OpenSchoolRoad(selection);
            rows.AddChild(route);
        }
    }

    private void PickRoadAbility(Ability ability)
    {
        if (_roadAbility == ability)
        {
            return;
        }
        _roadAbility = ability;
        DrawRoadSchools();
    }

    private void OpenSchoolRoad(DojoRoadSelection selection)
    {
        if (!_findingSchools || _run is not { Hero: { TravelTo: < 0 } hero } run
            || !selection.MatchesContext(hero.Id, _roadAbility))
        {
            return;
        }

        CampaignWorld world = run.World;
        DojoJourney school = selection.Journey;
        if (selection.IsOffered(world.DojosByRoad(hero, _roadAbility))
            && RoadRequested?.Invoke(school.Region, world.DojoDefs[school.Dojo]) == true)
        {
            Close();
        }
        else
        {
            DrawRoadSchools();
        }
    }

    private bool HandleRoadSchoolKey(InputEventKey key)
    {
        if (key.Keycode == Key.G && !key.ShiftPressed && !key.CtrlPressed && !key.AltPressed)
        {
            ToggleRoadSchools();
            return true;
        }
        if (!_findingSchools)
        {
            return false;
        }
        switch (key.Keycode)
        {
            case Key.Escape:
                ToggleRoadSchools();
                return true;
            case Key.Left or Key.Right:
                int index = Array.IndexOf(TrainableAbilities, _roadAbility);
                int offset = key.Keycode == Key.Left ? -1 : 1;
                PickRoadAbility(TrainableAbilities[(index + offset + TrainableAbilities.Length) % TrainableAbilities.Length]);
                return true;
            case Key.Enter or Key.KpEnter:
                if (_firstJourney is { } school)
                {
                    OpenSchoolRoad(school);
                }
                return true;
            default:
                return false;
        }
    }
}
