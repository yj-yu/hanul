using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client;

public partial class BattleScene
{
    private OptionButton? _fieldAdvisorPicker;
    private Button? _fieldAdvisorReport;
    private BattleAide? _advisorAide;
    private Character? _fieldAdvisor;
    private BattleAdvice? _shownFieldAdvice;

    private Control BuildFieldAdvisorPicker()
    {
        var box = new VBoxContainer();
        var picker = new OptionButton { Name = "FieldAdvisorPicker", ClipText = true, FitToLongestItem = false };
        picker.AddThemeFontOverride("font", PixelFont.Bold);
        picker.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
        picker.AddThemeColorOverride("font_color", UiPalette.Cream);
        picker.AddThemeStyleboxOverride("normal", UiKit.Box("button", 2));
        picker.AddThemeStyleboxOverride("hover", UiKit.Box("button_hover", 2));
        picker.AddThemeStyleboxOverride("pressed", UiKit.Box("button_pressed", 2));
        picker.ItemSelected += SelectFieldAdvisor;
        box.AddChild(picker);
        var report = Widgets.Button(Loc.T("부관 보고"), Vector2.Zero, Vector2.Zero, small: true);
        report.Name = "FieldAdvisorReport";
        report.Alignment = HorizontalAlignment.Left;
        report.Disabled = true;
        report.Pressed += () => _lastOrder = report.TooltipText;
        box.AddChild(report);
        _fieldAdvisorPicker = picker;
        _fieldAdvisorReport = report;
        box.Visible = false;
        return box;
    }

    private void UpdateFieldAdvisor()
    {
        if (_fieldAdvisorPicker is not { } picker || _fieldAdvisorReport is not { } report)
            return;
        bool available = CampaignHandoff.Active && _aide is not null && CampaignHandoff.ArmyOnSide(LocalSide) is not null;
        var panel = (Control)picker.GetParent();
        if (!available)
        {
            panel.Hide();
            return;
        }

        if (!ReferenceEquals(_advisorAide, _aide))
        {
            _advisorAide = _aide;
            _fieldAdvisor = null;
            _shownFieldAdvice = null;
            picker.Clear();
            picker.AddItem(Loc.T("전장 부관 선택"));
            CampaignRun run = CampaignHandoff.Run!;
            Army army = CampaignHandoff.ArmyOnSide(LocalSide)!;
            int preferredRow = 0;
            foreach (Character candidate in run.FieldAdvisorCandidates(army))
            {
                picker.AddItem(run.PersonName(candidate.Id), candidate.Id);
                int row = picker.ItemCount - 1;
                AdvisorProfile profile = AdvisorProfile.From(candidate, Ability.Command);
                picker.SetItemTooltip(row, FieldAdvisorTraits(candidate, profile));
                if (candidate.Id == run.PreferredFieldAdvisor)
                    preferredRow = row;
            }
            SelectFieldAdvisor(preferredRow);
        }

        panel.Visible = picker.ItemCount > 1;
        report.Visible = _fieldAdvisor != null;
        if (_aide!.LastAdvice is { } advice && _shownFieldAdvice != advice && _fieldAdvisor is { } person)
        {
            _shownFieldAdvice = advice;
            report.TooltipText = FieldAdviceText(person, advice);
            report.Disabled = false;
        }
    }

    private void SelectFieldAdvisor(long index)
    {
        if (_fieldAdvisorPicker is not { } picker || _aide is null || CampaignHandoff.Run is not { } run)
            return;
        int row = (int)index;
        int id = row == 0 ? -1 : picker.GetItemId(row);
        Character? person = run.World.CharacterById(id);
        _fieldAdvisor = person;
        run.PreferredFieldAdvisor = id;
        picker.Select(row);
        AdvisorProfile? profile = person is null ? null : AdvisorProfile.From(person, Ability.Command);
        _aide.Appoint(profile);
        picker.TooltipText = person is not null && profile is { } stats ? FieldAdvisorTraits(person, stats) : Loc.T("전장 부관 선택");
        _shownFieldAdvice = null;
        if (_fieldAdvisorReport is { } report)
        {
            report.Disabled = true;
            report.TooltipText = Loc.T("위임한 부대에 명령을 내리면 보고한다.");
        }
    }

    private static string FieldAdvisorTraits(Character person, AdvisorProfile profile) =>
        Loc.F("통솔 {0}, 충성 {1}. {2}, {3}. 후퇴 기준 사기 {4}.", profile.Skill, profile.Loyalty,
            PeopleText.Trait(person.TraitA), PeopleText.Trait(person.TraitB), profile.RetreatMorale);

    private static string FieldAdviceText(Character person, BattleAdvice advice) => advice.Kind switch
    {
        BattleAdviceKind.Withdraw => Loc.F("{0} 보고. {1}번 부대의 사기 {2}, 기준 {3}. 아군 엄호를 받아 후퇴시켰다.",
            person.Shown(), advice.Squad + 1, advice.Morale, advice.Threshold),
        BattleAdviceKind.Rally => Loc.F("{0} 보고. {1}번 부대의 사기 {2}가 복귀 기준 {3}에 닿아 다시 진격시켰다.",
            person.Shown(), advice.Squad + 1, advice.Morale, advice.Threshold),
        _ => Loc.F("{0} 보고. {1}번 부대의 사기 {2}가 후퇴 기준 {3}보다 높아 진격시켰다.",
            person.Shown(), advice.Squad + 1, advice.Morale, advice.Threshold),
    };
}
