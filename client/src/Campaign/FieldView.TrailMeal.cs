using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const int TrailMealIngredientsPerPage = DoorCard.MaxChoices - 3;
    private Button? _trailMealButton;
    private DoorCard? _trailMealCard;
    private int _trailMealPage;
    private int _trailMealCompanion = -1;
    private bool _chooseMealCompanion;

    private bool TrailMealOpen => _trailMealCard is { IsOpen: true };

    private void HideTrailMeal()
    {
        _trailMealCard?.Close();
        _trailMealButton?.Hide();
    }

    private void UpdateTrailMealButton(Character hero)
    {
        bool available = CanUseRoadControls && CanOfferTrailMeal(_run!, hero, _way);
        if (_trailMealButton is null && available)
        {
            _trailMealButton = Widgets.Button(Loc.T("길 위의 끼니"), Vector2.Zero, new Vector2(0, 16), small: true);
            _trailMealButton.Name = "TrailMealButton";
            _trailMealButton.Pressed += OpenTrailMeal;
            HBoxContainer row = RoadActionRow();
            row.AddChild(_trailMealButton);
            row.MoveChild(_trailMealButton, 0);
        }
        if (_trailMealButton is { } button)
        {
            button.Visible = available;
        }
    }

    internal bool CanOfferTrailMeal(CampaignRun run, Character hero, int way) =>
        !_postcardFrame && (!(Active && Visible) || (_run == run && _way == way && !_resuming && !InteractionOpen))
        && run.World.TrailMealIngredients(hero, way).Any();

    internal void OpenTrailMeal()
    {
        if (!CanUseRoadControls || _run?.Hero is not { } hero || !CanOfferTrailMeal(_run, hero, _way))
        {
            return;
        }

        if (_trailMealCard is null)
        {
            _trailMealCard = new DoorCard
            {
                Name = "TrailMealCard",
                Position = new Vector2((Width - 320f) * 0.5f, 12f),
                ZIndex = 5,
            };
            AddChild(_trailMealCard);
        }
        CancelFieldWalk();
        _moving = false;
        _trailMealPage = 0;
        _trailMealCompanion = -1;
        _chooseMealCompanion = false;
        int way = _way;
        _trailMealCard.Open(() => TrailMealChoices(way));
    }

    private (string, string, IReadOnlyList<DoorChoice>) TrailMealChoices(int way)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        string title = Loc.T("길 위의 끼니");
        Character hero = run.Hero!;
        var foods = world.TrailMealIngredients(hero, way).ToArray();
        string body = Loc.T("지금은 길에서 끼니를 지을 수 없다.");
        var choices = new List<DoorChoice>(DoorCard.MaxChoices);
        if (foods.Length > 0 && world.DailyOf(hero.Id) is { } needs)
        {
            var companions = new List<Character>(CampaignWorld.MaxCompanions);
            world.CompanionsOf(hero.Id, companions);
            companions.RemoveAll(person => !world.SharesTrailMealWith(hero, person));
            int portions = CampaignWorld.SharedTrailMealPortions;
            bool canShare = companions.Count > 0 && foods.Any(food => food.Units >= portions);
            Character? companion = companions.Find(person => person.Id == _trailMealCompanion);
            if (_chooseMealCompanion && canShare)
            {
                body = Loc.T("망태에 든 재료로 두 몫을 지어 함께 먹을 길벗을 고른다.");
                foreach (Character person in companions)
                {
                    choices.Add(new DoorChoice(Loc.F("{0}와 함께 먹기", run.PersonName(person.Id)), null,
                        () =>
                        {
                            _trailMealCompanion = person.Id;
                            _chooseMealCompanion = false;
                            _trailMealPage = 0;
                        }, KeepOpen: true));
                }
                choices.Add(new DoorChoice(Loc.T("혼자 끼니 짓기"), null,
                    () => _chooseMealCompanion = false, KeepOpen: true));
            }
            else
            {
                _chooseMealCompanion = false;
                if (!canShare || companion is null)
                {
                    _trailMealCompanion = -1;
                    companion = null;
                }
                else
                {
                    foods = foods.Where(food => food.Units >= portions).ToArray();
                }

                body = companion is null
                    ? Loc.F("{0}시간 쉬며 망태의 재료 하나로 끼니를 짓는다.\n허기 −{1}, 피로 −{2}",
                        CampaignWorld.TrailMealHours, Math.Min(needs.Hunger, CampaignWorld.MealFill),
                        Math.Min(needs.Fatigue, CampaignWorld.TrailMealRest))
                    : Loc.F("{0}와 {1}시간 쉬며 재료 {2}개를 쓴다.\n허기 −{3}, 피로 −{4}, 서로 호감 최대 +{5}, 길벗 충성 최대 +{6}",
                        run.PersonName(companion.Id), CampaignWorld.TrailMealHours, portions,
                        Math.Min(needs.Hunger, CampaignWorld.MealFill), Math.Min(needs.Fatigue, CampaignWorld.TrailMealRest),
                        CampaignWorld.SharedTrailMealRegard, CampaignWorld.SharedTrailMealLoyalty);
                int target = companion?.Id ?? -1;
                int perPage = canShare ? TrailMealIngredientsPerPage : DoorCard.MaxChoices - 2;
                int pages = (foods.Length + perPage - 1) / perPage;
                _trailMealPage = Math.Min(_trailMealPage, pages - 1);
                foreach ((int ingredient, int count) in foods.Skip(_trailMealPage * perPage).Take(perPage))
                {
                    string name = world.CommodityList[ingredient].Names.Local();
                    string choice = target < 0 ? Loc.F("{0} 하나로 끼니를 짓는다", name) : Loc.F("{0} {1}개로 함께 먹기", name, portions);
                    choices.Add(new DoorChoice(choice, null,
                        () => run.CookTrailMeal(way, ingredient, target), Loc.F("{0}개 남음", count)));
                }
                if (pages > 1)
                {
                    choices.Add(new DoorChoice(Loc.F("다른 재료, {0}/{1}", _trailMealPage + 1, pages), null,
                        () => _trailMealPage = (_trailMealPage + 1) % pages, KeepOpen: true));
                }
                if (canShare)
                {
                    string change = target < 0 ? Loc.T("길벗과 두 몫을 나눈다") : Loc.T("혼자 끼니 짓기");
                    choices.Add(new DoorChoice(change, null,
                        () =>
                        {
                            _chooseMealCompanion = target < 0;
                            _trailMealCompanion = -1;
                            _trailMealPage = 0;
                        }, KeepOpen: true));
                }
            }
        }
        choices.Add(new DoorChoice(Loc.T("닫기"), null, () => { }));
        return (title, body, choices);
    }
}
