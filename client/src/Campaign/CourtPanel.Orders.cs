using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CourtPanel
{
    private PopupMenu? _courtOrders;
    private (CampaignRun Run, int Faction, int Person, Key Key)? _pendingCourtOrder;

    private void BuildCourtOrderMenu()
    {
        _courtOrders = new PopupMenu
        {
            Name = "CourtOrderTargets",
            MinSize = new Vector2I(196, 0),
            MaxSize = new Vector2I(420, 384),
        };
        _courtOrders.AddThemeStyleboxOverride("panel", UiTheme.Flat(UiTheme.SurfaceRaised, UiTheme.HairlineStrong,
            UiTheme.RadiusPanel, content: new[] { 9, 8, 9, 8 }));
        _courtOrders.AddThemeStyleboxOverride("hover", UiTheme.Flat(UiTheme.CommandHover, Colors.Transparent,
            UiTheme.RadiusSmall, borderWidth: 0));
        _courtOrders.AddThemeFontOverride("font", PixelFont.Bold);
        _courtOrders.AddThemeFontOverride("font_separator", PixelFont.Bold);
        _courtOrders.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
        _courtOrders.AddThemeFontSizeOverride("font_separator_size", PixelFont.SmallSize);
        _courtOrders.AddThemeColorOverride("font_color", UiPalette.Cream);
        _courtOrders.AddThemeColorOverride("font_separator_color", UiPalette.GoldHi);
        _courtOrders.AddThemeConstantOverride("v_separation", 5);
        _courtOrders.IdPressed += ConfirmCourtOrder;
        AddChild(_courtOrders);
    }

    private string CourtPersonActions(CampaignWorld world, int faction)
    {
        if (Selected is not { } person)
        {
            return string.Empty;
        }

        var actions = new List<string>();
        if (world.Armies.Any(army => world.CanAppoint(faction, person, CharacterPost.General, army.Id)))
        {
            actions.Add("G " + CourtOrderLabel(Key.G));
        }
        if (Enumerable.Range(0, world.Regions.Count).Any(region => world.CanAppoint(faction, person, CharacterPost.Governor, region)))
        {
            actions.Add("T " + CourtOrderLabel(Key.T));
        }
        if (person.Rank >= Character.FiefRank && person.Fief < 0
            && Enumerable.Range(0, world.Regions.Count).Any(region => world.GrantObstacle(faction, person, region) is null))
        {
            actions.Add("F " + CourtOrderLabel(Key.F));
        }
        if (person.Post is CharacterPost.General or CharacterPost.Governor && world.CanAppoint(faction, person, CharacterPost.Courtier, -1))
        {
            actions.Add("V " + Loc.T("직책에서 물리기"));
        }
        if (person.Post == CharacterPost.Child)
        {
            actions.Add("E " + CourtOrderLabel(Key.E));
        }
        if (world.CanNameCourtHeir(faction, person))
        {
            actions.Add("N " + Loc.T("후계 지명"));
        }
        if (SpareOf(world, faction, person) is not null)
        {
            actions.Add("I " + Loc.T("선물 내리기"));
        }
        if (world.RulerOf(faction) is { } ruler && world.CanProposeCourtMarriage(faction, ruler, person))
        {
            actions.Add("W " + Loc.T("군주의 청혼"));
        }
        if (person.IsAdultAt(world.Day, world.DaysPerYear))
        {
            actions.Add("Q " + Loc.T("혼처 견주기"));
        }
        return string.Join(PanelChrome.ActionSeparator, actions);
    }

    private void ShowCourtOrderMenu(CampaignWorld world, int faction, Character person, Key key)
    {
        PopupMenu menu = _courtOrders!;
        menu.Clear();
        menu.AddSeparator(CourtOrderLabel(key));
        switch (key)
        {
            case Key.G:
                foreach (Army army in world.Armies)
                {
                    if (CanIssueCourtOrder(world, faction, person, key, army.Id))
                    {
                        string place = _run!.RegionName(army.Node);
                        menu.AddItem($"{_run.ArmyName(army.Id)} ({place})", army.Id);
                        FieldCommandAssessment fit = world.AssessFieldCommand(army, person);
                        string detail = Loc.F("지휘 적합도 {0} (무예와 통솔 {1}, 전과 {2}, 현지 경험 {3}, 전우 {4}, 조정 신뢰 {5})",
                            fit.Total, fit.Ability, fit.Service, fit.LocalExperience, fit.Comrades, fit.Trust);
                        if (world.CharacterById(army.General) is { IsAlive: true } previous)
                        {
                            detail = Loc.F("현재 장수 {0}", previous.Shown()) + "\n" + detail;
                        }

                        menu.SetItemTooltip(menu.ItemCount - 1, detail);
                    }
                }
                break;
            case Key.T:
            case Key.F:
                foreach (int region in Enumerable.Range(0, world.Regions.Count)
                    .Where(region => CanIssueCourtOrder(world, faction, person, key, region))
                    .OrderBy(region => _run!.RegionName(region), StringComparer.CurrentCulture))
                {
                    menu.AddItem(_run!.RegionName(region), region);
                    if (key == Key.F)
                    {
                        menu.SetItemTooltip(menu.ItemCount - 1, Loc.T("봉토 수입의 4분의 1이 가신에게 돌아간다."));
                    }
                    else if (world.GovernorOf(region) is { } governor)
                    {
                        menu.SetItemTooltip(menu.ItemCount - 1, Loc.F("현재 총독 {0}", governor.Shown()));
                    }
                }
                break;
            case Key.E:
                for (int ability = 0; ability < Character.AbilityCount; ability++)
                {
                    if (CanIssueCourtOrder(world, faction, person, key, ability))
                    {
                        menu.AddItem(PeopleText.Ability((Ability)ability), ability);
                    }
                }
                break;
        }

        if (menu.ItemCount == 1)
        {
            Notice(Loc.T("지금은 이 명령을 내릴 수 없다."));
            return;
        }

        _pendingCourtOrder = (_run!, faction, person.Id, key);
        menu.ResetSize();
        menu.PopupCentered();
    }

    private static string CourtOrderLabel(Key key) => key switch
    {
        Key.G => Loc.T("장수 임명"),
        Key.T => Loc.T("총독 임명"),
        Key.F => Loc.T("봉토 내리기"),
        _ => Loc.T("교육 분야 고르기"),
    };

    private static bool CanIssueCourtOrder(CampaignWorld world, int faction, Character person, Key key, int target) => key switch
    {
        Key.G => world.CanAppoint(faction, person, CharacterPost.General, target),
        Key.T => world.CanAppoint(faction, person, CharacterPost.Governor, target),
        Key.F => world.GrantObstacle(faction, person, target) is null,
        Key.E => person.IsAlive && person.Faction == faction && person.Post == CharacterPost.Child
            && target >= 0 && target < Character.AbilityCount && person.Education != target,
        _ => false,
    };

    private void ConfirmCourtOrder(long id)
    {
        var pending = _pendingCourtOrder;
        _pendingCourtOrder = null;
        if (pending is not { } order || _run != order.Run || !_run.RulesCourt || _run.ViewFaction != order.Faction
            || _page != Page.Court || Selected is not { } person || person.Id != order.Person)
        {
            return;
        }

        int target = (int)id;
        if (!CanIssueCourtOrder(_run.World, order.Faction, person, order.Key, target))
        {
            Notice(Loc.T("지금은 이 명령을 내릴 수 없다."));
            return;
        }

        switch (order.Key)
        {
            case Key.G:
                _run.Appoint(person.Id, CharacterPost.General, target);
                Notice(Loc.F("{0} {1}의 장수로 임명했다.", PeopleText.Object(person.Shown()), _run.ArmyName(target)));
                break;
            case Key.T:
                _run.Appoint(person.Id, CharacterPost.Governor, target);
                var culture = _run.World.RegionData(target).Culture;
                bool local = person.Culture == culture && culture != _run.World.Factions[order.Faction].Culture
                    && _run.World.AcceptanceOf(order.Faction, culture) < CampaignWorld.FullAcceptance;
                string appointment = Loc.F("{0} {1}의 총독으로 임명했다.", PeopleText.Object(person.Shown()), _run.RegionName(target));
                Notice(local ? appointment + " " + Loc.T("이 고을 출신이라 주민과 어울리기 쉽다.") : appointment);
                break;
            case Key.F:
                _run.GrantFief(person.Id, target);
                Notice(Loc.F("{0}에게 {1} 봉토로 내렸다.", person.Shown(), PeopleText.Object(_run.RegionName(target))));
                break;
            case Key.E:
                _run.Educate(person.Id, (Ability)target);
                Notice(Loc.F("{0}에게 {1} 가르친다", person.Shown(), PeopleText.Object(PeopleText.Ability((Ability)target))));
                break;
        }

        if (!_run.Time.Running)
        {
            _run.StepOnce(wait: false);
        }
        GameAudio.UiConfirm();
    }
}
