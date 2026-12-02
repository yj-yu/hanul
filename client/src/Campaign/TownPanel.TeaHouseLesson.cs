using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class TownPanel
{
    private const int TeaHouseLessonRow = int.MaxValue - 1;
    private TeaHouseLessonQuote? _teaHouseOffer;

    private void CollectTeaHouseLesson(CampaignWorld world, Character hero)
    {
        _teaHouseOffer = world.TeaHouseLessonOf(hero);
        if (_teaHouseOffer is { } offer)
        {
            Row(TeaHouseLessonRow, UiPalette.GoldHi,
                Loc.T("찻집 수업"), "—", $"+{offer.Practice}", LifeText.AbilityName(world.SkillList[offer.Skill].Ability),
                Loc.F("{0}에게 배움 · 은 {1} · {2}시간", _run!.PersonName(offer.Mentor), offer.Silver, CampaignWorld.InteractionHours));
        }
    }

    private bool TeaHouseLessonKey(InputEventKey key, CampaignWorld world, Character hero)
    {
        if (Enter(key) && Picked(out int row) && row == TeaHouseLessonRow && _teaHouseOffer is { } offer)
        {
            if (world.CanTakeTeaHouseLesson(hero, offer))
            {
                Act(() => _run!.TakeTeaHouseLesson(offer));
                Refresh();
            }
            else
            {
                Notice(Loc.T("찻집 수업 조건이 바뀌었다."));
            }

            return true;
        }

        return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }

    private string TeaHouseLessonDetail(CampaignWorld world, TeaHouseLessonQuote offer) =>
        Loc.F("찻집 주인 {0}에게 {1} 숙련을 배운다. 수업료 은 {2}은 주인에게 가고 찻집 수입에 잡힌다. {3}시간 · 숙련 최대 +{4}.",
            _run!.PersonName(offer.Mentor), world.SkillList[offer.Skill].Names.Local(),
            offer.Silver, CampaignWorld.InteractionHours, offer.Practice);
}
