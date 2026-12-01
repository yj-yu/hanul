using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const int TrailMealIngredientsPerPage = DoorCard.MaxChoices - 2;
    private Button? _trailMealButton;
    private DoorCard? _trailMealCard;
    private int _trailMealPage;

    private bool TrailMealOpen => _trailMealCard is { IsOpen: true };

    private void HideTrailMeal()
    {
        _trailMealCard?.Close();
        _trailMealButton?.Hide();
    }

    private void UpdateTrailMealButton(CampaignWorld world, Character hero)
    {
        bool available = !InteractionOpen && world.IsHalted(hero) && world.TrailMealIngredients(hero, _way).Any();
        if (_trailMealButton is null && available)
        {
            _trailMealButton = Widgets.Button(Loc.T("길 위의 끼니"), new Vector2(Width - 81, Height - 23),
                new Vector2(74, 16), small: true);
            _trailMealButton.Name = "TrailMealButton";
            _trailMealButton.ZIndex = 4;
            _trailMealButton.Pressed += OpenTrailMeal;
            AddChild(_trailMealButton);
        }
        if (_trailMealButton is { } button && button.Visible != available)
        {
            button.Visible = available;
        }
    }

    private void OpenTrailMeal()
    {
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
            body = Loc.F("{0}시간 쉬며 망태의 재료 하나로 끼니를 짓는다.\n허기 −{1} · 피로 −{2}",
                CampaignWorld.TrailMealHours, Math.Min(needs.Hunger, CampaignWorld.MealFill),
                Math.Min(needs.Fatigue, CampaignWorld.TrailMealRest));
            int pages = (foods.Length + TrailMealIngredientsPerPage - 1) / TrailMealIngredientsPerPage;
            _trailMealPage = Math.Min(_trailMealPage, pages - 1);
            foreach ((int ingredient, int count) in foods.Skip(_trailMealPage * TrailMealIngredientsPerPage).Take(TrailMealIngredientsPerPage))
            {
                string name = world.CommodityList[ingredient].Names.Local();
                choices.Add(new DoorChoice(Loc.F("{0} 하나로 끼니를 짓는다", name), null,
                    () => run.CookTrailMeal(way, ingredient), Loc.F("{0}개 남음", count)));
            }
            if (pages > 1)
            {
                choices.Add(new DoorChoice(Loc.F("다른 재료 · {0}/{1}", _trailMealPage + 1, pages), null,
                    () => _trailMealPage = (_trailMealPage + 1) % pages, KeepOpen: true));
            }
        }
        choices.Add(new DoorChoice(Loc.T("닫기"), null, () => { }));
        return (title, body, choices);
    }
}
