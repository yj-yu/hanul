using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>
/// The notice board (방) in the town square: the news heard in this town, the wanted notices the courts have put up
/// and, on a festival, its notice. Walk up and press E (or click it) to read it on the door card.
/// </summary>
public sealed partial class TownView
{
    private static readonly Color BoardWood = new("#6b4a2e");
    private static readonly Color BoardDark = new("#3e2a1a");
    private static readonly Color Paper = new("#efe4c8");

    private Vector2? _board;
    private bool _atBoard;

    /// <summary>Puts the board at the edge of the square, on an open street tile near the centre.</summary>
    private void PlaceBoard()
    {
        _board = null;
        TownPlan plan = _plan!;
        for (int r = 1; r < 6 && _board is null; r++)
        {
            for (int dx = -r; dx <= r && _board is null; dx++)
            {
                int x = plan.CenterX + dx;
                int y = plan.CenterY - r;
                if (plan.InBounds(x, y) && _street[y * plan.Width + x] && plan.InBounds(x, y - 1) && !_street[(y - 1) * plan.Width + x])
                {
                    _board = TileCentre(new Vector2I(x, y)) - new Vector2(0, 5);
                }
            }
        }
    }

    private void DrawBoard(Node2D canvas)
    {
        if (_board is not { } at)
        {
            return;
        }

        canvas.DrawRect(new Rect2(at.X - 9, at.Y - 1, 18, 3), new Color(0, 0, 0, 0.25f));
        canvas.DrawRect(new Rect2(at.X - 8, at.Y - 18, 2, 18), BoardDark);
        canvas.DrawRect(new Rect2(at.X + 6, at.Y - 18, 2, 18), BoardDark);
        canvas.DrawRect(new Rect2(at.X - 9, at.Y - 19, 18, 12), BoardWood);
        canvas.DrawRect(new Rect2(at.X - 10, at.Y - 21, 20, 2), BoardDark);
        canvas.DrawRect(new Rect2(at.X - 7, at.Y - 17, 5, 6), Paper);
        canvas.DrawRect(new Rect2(at.X - 1, at.Y - 18, 4, 5), Paper.Darkened(0.06f));
        canvas.DrawRect(new Rect2(at.X + 4, at.Y - 16, 3, 5), Paper);
        canvas.DrawRect(new Rect2(at.X - 6, at.Y - 15, 3, 1), BoardDark);
        canvas.DrawRect(new Rect2(at.X, at.Y - 16, 2, 1), new Color("#a8392f"));
        if (_atBoard && !InnOpen)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(_time * 4f);
            canvas.DrawRect(new Rect2(at.X - 10, at.Y - 22, 20, 16), new Color(UiPalette.GoldHi, 0.35f + 0.3f * pulse), filled: false, width: 1f);
        }
    }

    /// <summary>The board as the door card shows it.</summary>
    private (string Title, string Body, IReadOnlyList<DoorChoice> Choices) BoardCard()
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        var lines = new List<string>();
        if (_festival is not null)
        {
            lines.Add(_festivalEve ? Loc.F("〔알림〕 내일은 {0}. 온 고을이 함께 지킨다.", _festival.Names.Local()) : Loc.F("〔알림〕 오늘은 {0}. 모두 광장으로!", _festival.Names.Local()));
        }

        List<WantedPoster> open = world.OpenWanted();
        open.Sort((a, b) => b.Reward != a.Reward ? b.Reward.CompareTo(a.Reward) : a.Id.CompareTo(b.Id));
        for (int i = 0; i < Math.Min(3, open.Count); i++)
        {
            WantedPoster poster = open[i];
            string who = world.CharacterById(poster.Target)?.Shown() ?? Loc.T("도적 괴수");
            int index = world.WantedIndexOf(poster.Notice);
            string words = index >= 0 ? world.WantedDefs[index].Text.Local().Replace("{name}", who, StringComparison.Ordinal) : who;
            lines.Add(Loc.F("〔수배〕 {0} — 은 {1}", words, poster.Reward));
        }

        int holder = world.Regions[_region].Owner;
        foreach (Mission delivery in world.Missions.Where(m => m.Faction == holder && m.State == MissionState.Open
            && m.Kind == MissionKind.DeliverRelief).Take(1))
        {
            lines.Add(Loc.F("〔구호〕 {0}, {1}일 남음", run.MissionTarget(delivery), Math.Max(0, delivery.DueDay - world.Day)));
        }

        foreach (Rumour rumour in world.RumoursHeardAt(_region, 4))
        {
            lines.Add(Loc.F("〔소문〕 {0}", SoulText.RumourAt(run, rumour, _region)));
        }

        if (lines.Count == 0)
        {
            lines.Add(Loc.T("붙은 방이 없다. 바람에 찢긴 종이 귀퉁이만 펄럭인다."));
        }

        var choices = new List<DoorChoice>
        {
            new(Loc.T("관아 일거리를 본다"), null, () => VenueEntered?.Invoke("office"), Loc.T("심부름, 호위, 천거")),
        };
        if (holder >= 0)
        {
            choices.Insert(0, new DoorChoice(Loc.T("이 고을의 임무판을 본다"), null, () => VenueEntered?.Invoke("missions")));
        }

        OfferDispatch(choices, atOffice: false);
        return (Loc.F("{0} 방(榜)", run.RegionName(_region)), string.Join("\n", lines), choices);
    }

    private void ReadBoard()
    {
        GameAudio.Play("bookFlip2", -10f, 100);
        ClearWalk();
        _card!.Open(BoardCard);
    }
}
