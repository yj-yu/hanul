using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CourtPanel
{
    private Label? _companyBudgetLabel;
    private (CampaignWorld World, int Tick, int Hero, int Selected, bool English)? _companyBudgetKey;
    private CompanyWageBudget _companyBudget;

    private void BuildCompanyBudget()
    {
        _companyBudgetLabel = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(348, 7), new Vector2(246, 13),
            UiPalette.GoldHi, HorizontalAlignment.Right);
        _companyBudgetLabel.ClipText = true;
        _companyBudgetLabel.MouseFilter = MouseFilterEnum.Pass;
        _companyBudgetLabel.Hide();
        AddChild(_companyBudgetLabel);
    }

    private void PaintCompanyBudget(CampaignWorld world, Character? hero)
    {
        if (hero is null)
        {
            _companyBudget = default;
            _companyBudgetKey = null;
            _companyBudgetLabel!.Hide();
            return;
        }

        int selected = Selected?.Id ?? -1;
        var key = (world, world.Tick, hero.Id, selected, Loc.IsEnglish);
        if (_companyBudgetKey == key)
        {
            return;
        }

        _companyBudgetKey = key;
        _companyBudget = world.CompanyWageBudgetOf(hero, selected);
        _companyBudgetLabel!.Visible = _companyBudget.Companions > 0;
        if (_companyBudgetLabel.Visible)
        {
            _companyBudgetLabel.Text = Loc.F("길벗 급료 {0}은 · 현재 {1}은", _companyBudget.Due, _companyBudget.Purse);
            _companyBudgetLabel.TooltipText = Loc.T("다음 급료를 지금 가진 은과 길벗으로 견준다. 이후의 수입과 지출에 따라 달라진다.");
            _companyBudgetLabel.AddThemeColorOverride("font_color", _companyBudget.Due > _companyBudget.Purse ? UiPalette.Vermilion : UiPalette.GoldHi);
        }
    }

    private string CompanyWageLine(Character person, CompanionWageBudget wage)
    {
        if (wage.Due == 0)
        {
            return Loc.T("살림을 함께 쓰는 길벗");
        }

        if (wage.Covered)
        {
            return Loc.F("하루 급료 {0}은 · 낼 수 있음 · 충성 {1}", wage.Due, person.Loyalty);
        }

        return person.Loyalty <= CampaignWorld.UnpaidCompanionLoyalty
            ? Loc.F("하루 급료 {0}은 · 현재 감당 못 함 · 미지급 시 떠날 수 있음", wage.Due)
            : Loc.F("하루 급료 {0}은 · 현재 감당 못 함 · 미지급 시 충성 -{1}", wage.Due, CampaignWorld.UnpaidCompanionLoyalty);
    }
}
