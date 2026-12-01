using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DoorCard? _campGamesCard;
    private int _campGamePage;
    private int _campGameDetail = -1;
    private (CampaignRun Run, int Tick)? _campGameQueued;

    private void ShowCampGames()
    {
        if (_run is null || _run.AwaitingBattle is not null || _hudLayer is null)
        {
            return;
        }
        if (_campGamesCard is null)
        {
            _campGamesCard = new DoorCard
            {
                Name = "CampGames",
                Position = new Vector2((ViewWidth - 320f) / 2, 50),
                ZIndex = 9,
            };
            _hudLayer.AddChild(_campGamesCard);
            _run.EventSeen += CampGameHeld;
        }
        _campProvisionCard?.Close();
        _reinforcementCard?.Close();
        _explorePanel?.DismissArrival();
        _campGamePage = 0;
        _campGameDetail = -1;
        _campGamesCard.Open(CampGameChoices);
    }

    private (string Title, string Body, IReadOnlyList<DoorChoice> Choices) CampGameChoices()
    {
        CampaignRun run = _run!;
        DoorCard card = _campGamesCard!;
        string title = Loc.T("진중 놀이");
        var close = new DoorChoice(Loc.T("닫기"), null, card.Close);
        if (run.Hero is not { } hero || World.ArmyLedBy(hero.Id) is not { } army)
        {
            return (title, Loc.T("이끄는 군사가 없다"), new[] { close });
        }
        IReadOnlyList<int> games = World.CampGamesFor(army);
        if (games.Count == 0)
        {
            return (title, Loc.T("이 군사가 아는 놀이가 없다"), new[] { close });
        }

        if (games.Contains(_campGameDetail))
        {
            int game = _campGameDetail;
            CampGameDef def = World.CampGameDefs[game];
            CampGameQuote quote = World.QuoteCampGame(hero, army, game);
            string? reason = CampGameBlock(run, hero, army, game);
            string body = def.Description.Local() + "\n" + Loc.F("사기 {0} → {1} · 피로 {2} → {3} · 은 {4}",
                army.Morale.FloorToInt(), quote.Morale.FloorToInt(), army.Fatigue.FloorToInt(), quote.Fatigue.FloorToInt(), quote.Silver);
            return (def.Names.Local(), body, new[]
            {
                new DoorChoice(Loc.T("놀이 열기"), reason, () => StartCampGame(run, hero, army, game), KeepOpen: true),
                new DoorChoice(Loc.T("놀이 목록"), null, () => _campGameDetail = -1, KeepOpen: true),
                close,
            });
        }

        string summary = Loc.F("군사 사기 {0} · 피로 {1}", army.Morale.FloorToInt(), army.Fatigue.FloorToInt())
            + "  ·  " + Loc.F("보유 은 {0}", hero.Silver);
        const int pageSize = DoorCard.MaxChoices - 2;
        int pages = (games.Count + pageSize - 1) / pageSize;
        _campGamePage = Math.Clamp(_campGamePage, 0, pages - 1);
        var choices = new List<DoorChoice>(DoorCard.MaxChoices);
        foreach (int game in games.Skip(_campGamePage * pageSize).Take(pageSize))
        {
            CampGameDef def = World.CampGameDefs[game];
            CampGameQuote quote = World.QuoteCampGame(hero, army, game);
            string hint = Loc.F("사기 +{0} · 피로 −{1} · 은 {2}", (quote.Morale - army.Morale).FloorToInt(),
                (army.Fatigue - quote.Fatigue).FloorToInt(), quote.Silver);
            choices.Add(new DoorChoice(def.Names.Local(), null, () => _campGameDetail = game, hint, KeepOpen: true));
        }
        if (pages > 1)
        {
            choices.Add(new DoorChoice(Loc.F("다른 놀이 · {0}/{1}", _campGamePage + 1, pages), null,
                () => _campGamePage = (_campGamePage + 1) % pages, KeepOpen: true));
        }
        choices.Add(close);
        return (title, summary, choices);
    }

    private string? CampGameBlock(CampaignRun run, Character hero, Army army, int game)
    {
        if (_campGameQueued == (run, World.Tick))
        {
            return Loc.T("시간이 흐르면 선택이 반영된다");
        }

        return World.CampGameObstacle(hero, game) switch
        {
            null => null,
            "army" => Loc.T("이끄는 군사가 없다"),
            "march" => Loc.T("군사가 행군하거나 싸우는 중에는 놀이를 열 수 없다"),
            "game" => Loc.T("이 군사가 아는 놀이가 없다"),
            "rooster" => Loc.T("진중 투계를 열려면 싸움닭이 있어야 한다"),
            "soon" => Loc.F("다음 진중 놀이까지 {0}일", World.LastCampGameOf(army.Id) + CampaignWorld.CampGameEvery - World.Day),
            "rested" => Loc.T("군사의 사기가 이미 가득하고 지치지도 않았다"),
            "silver" => Loc.T("상금으로 내릴 은이 모자란다"),
            _ => Loc.T("지금은 놀이를 열 수 없다"),
        };
    }

    private void StartCampGame(CampaignRun run, Character hero, Army army, int game)
    {
        if (run != _run || World.ArmyLedBy(hero.Id) != army || CampGameBlock(run, hero, army, game) is not null)
        {
            return;
        }
        _campGameQueued = (run, World.Tick);
        run.HoldCampGame(game);
    }

    private void CampGameHeld(CampaignEvent entry)
    {
        if (entry.Kind == CampaignEventKind.CampGameHeld && entry.CharacterA == _run?.HeroId && _campGamesCard is { IsOpen: true } card)
        {
            card.Notice(Loc.F("놀이를 열었다 · 사기 +{0} · 피로 −{1}", entry.Amount, entry.ArmyB));
        }
    }
}
