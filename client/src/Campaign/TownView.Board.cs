using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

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
    private (int Tick, int Hero, bool Searching, bool Settled, bool Speaker, bool Served)? _boardEdition;
    private int _paperCount;
    private bool _sealedLetter;
    private BoardSignal _boardSignal;
    private float _nextBoardCheck;

    // The last stride to the board still counts as movement when it opens.
    // Never displace a previous appointment while reading a new notice.
    private bool FreeAtNotice => Active && !Building && !Inside && !Chatting && !RestingInTown
        && _board is { } board && board.DistanceSquaredTo(_hero) < 14f * 14f
        && _walkPath.Count == 0 && !HasDetour && _pausedDoor == null && _pausedContact == null
        && _outboundRoad == null && _streetSpeaker == null && _errandWalk == null && _restPartner == null
        && !_joinLunch && !_walkingWithGuard && !_joinedWatch && _marketOrigin < 0 && _marketReturn == null
        && _returningToLoad == null && _doorWorker == null && !MayArrange();

    private void ShowBoard(TownSpatialView view, float moon)
    {
        if (_board == null || _run is not { } run)
        {
            view.ShowStreetBoard(null, false, moon);
            return;
        }
        // The painted sheets describe this town's news. Do not format
        // text or ask the court for a route on every presentation frame.
        var world = run.World;
        var edition = (world.Tick, run.HeroId, _searchShift is { Entering: null },
            _watchTrail?.Settled == true, WatchSpeaker != null, _watchTrail?.Served == true);
        if (_boardEdition != edition && (_boardEdition == null || _time >= _nextBoardCheck))
        {
            _boardEdition = edition;
            _nextBoardCheck = _time + .5f;
            var seen = (_paperCount, _sealedLetter, _boardSignal);
            _paperCount = CountNotices(world);
            _sealedLetter = run.LetterFrom(_region).HasValue;
            _boardSignal = HomecomingSignal();
            if (_boardSignal == BoardSignal.None && SquareOffers(run).Guide is { } road)
                _boardSignal = road.Watch.HasValue ? BoardSignal.Escort : BoardSignal.Trade;
            if (seen != (_paperCount, _sealedLetter, _boardSignal)) _pointerSample = null;
        }
        view.ShowStreetBoard(view.RoomView ? _courtBoard : _board,
            view.RoomView ? _exitCrossing.Board : !Building && (_pendingBoard || _atBoard || _pointedBoard), moon,
            _paperCount, _sealedLetter, _boardSignal);
    }

    // At most three sheets fit between the posts. Scan the same sources
    // as BoardCard, stopping as soon as the board is full.
    private int CountNotices(CampaignWorld world)
    {
        int count = _festival != null ? 1 : 0;
        var wanted = world.WantedPosters;
        for (int i = wanted.Count - 1; i >= 0; --i)
            if (wanted[i].Status == WantedStatus.Open && ++count >= 3) return 3;
        if (BoardRelief(world) != null && ++count >= 3) return 3;
        var news = world.Rumours;
        for (int i = news.Count - 1; i >= 0 && count < 3; --i)
            if (!news[i].Debunked && world.RumourKnownAt(news[i], _region)) ++count;
        return count;
    }

    private Mission? BoardRelief(CampaignWorld world)
    {
        int holder = world.Regions[_region].Owner;
        var missions = world.Missions;
        for (int i = 0; i < missions.Count; ++i)
            if (missions[i] is { State: MissionState.Open, Kind: MissionKind.DeliverRelief } mission
                && mission.Faction == holder) return mission;
        return null;
    }

    // The old painted rectangle lives in map space. A ray through the
    // far end of an eave can land on that rectangle a whole street away.
    private bool BoardAtView(Vector2 pointer) => _board is { } at &&
        (SpatialActive ? _spatial!.HitsStreetBoard(pointer)
                       : new Rect2(at - new Vector2(10, 22), new Vector2(20, 24)).HasPoint(ToWorld(pointer)));

    private void WalkToBoard(Vector2 board)
    {
        ClearWalk();
        _pendingBoard = true;
        WalkTo(board + Vector2.Down * 6f);
    }

    /// <summary>Puts the board at the edge of the square, on an open street tile near the centre.</summary>
    private void PlaceBoard()
    {
        _boardEdition = null;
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
                    // On a waterfront approach the civic roof can stand
                    // between the player and both faces of the board. Use
                    // the near edge of the same paving, keeping a full
                    // step on open ground. Never move it on orbit/hover.
                    int lotId = _occupancy[(y - 1) * plan.Width + x] - 1;
                    bool inEaves = lotId >= 0 && plan.LotById(lotId) is { } lot
                        && _defs[lot.Structure].Shape is not (StructureShape.Field or StructureShape.Stall)
                        && plan.InBounds(x, y + 1) && plan[x, y + 1] == TownTile.Plaza
                        && !_blocked[(y + 1) * plan.Width + x] && _run is { } run
                        && TownSpatialView.ArrivalForeground(plan, Tile, run.World.RegionData(_region).Terrain, _region).Y < -.1f;
                    _board = TileCentre(new Vector2I(x, y)) + Vector2.Down * (inEaves ? 7f : -5f);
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
        if (BoardRelief(world) is { } delivery)
        {
            lines.Add(Loc.F("〔구호〕 {0}, {1}일 남음", run.MissionTarget(delivery), Math.Max(0, delivery.DueDay - world.Day)));
        }

        foreach (Rumour rumour in world.RumoursHeardAt(_region, 4))
        {
            lines.Add(Loc.F("〔소문〕 {0}", SoulText.RumourAt(run, rumour, _region)));
        }

        _paperCount = Math.Min(3, lines.Count);
        _sealedLetter = run.LetterFrom(_region).HasValue;
        var local = new List<DoorChoice>(3);
        if (BoardHomecoming() is { } visit) local.Add(visit);
        var (guide, trader) = SquareOffers(run);
        if (guide != null && CanJoinPostedGuide(guide)) local.Add(BoardDeparture(run, guide));
        if (trader != null && CanJoinPostedGuide(trader)) local.Add(BoardDeparture(run, trader));
        if (lines.Count == 0 && !_sealedLetter && local.Count == 0)
        {
            lines.Add(Loc.T("붙은 방이 없다. 바람에 찢긴 종이 귀퉁이만 펄럭인다."));
        }

        var choices = new List<DoorChoice>
        {
            new(Loc.T("관아 일거리를 본다"), null, () => VenueEntered?.Invoke("office")),
        };
        // Keep active and recently closed court business accessible. On a
        // quiet day the first paper belongs to somebody here in the square.
        if (local.Count != 0 && !HasCourtNotices(run, holder))
        {
            choices.Insert(0, local[0]);
            local.RemoveAt(0);
        }
        else if (holder >= 0)
        {
            choices.Insert(0, new DoorChoice(Loc.T("이 고을의 임무판을 본다"), null, () => VenueEntered?.Invoke("missions")));
        }

        OfferDispatch(choices, atOffice: false);
        choices.AddRange(local);
        return (Loc.F("{0} 방(榜)", run.RegionName(_region)), string.Join("\n", lines), choices);
    }

    private static bool HasCourtNotices(CampaignRun run, int faction)
    {
        if (faction < 0) return false;
        foreach (Mission mission in run.World.Missions)
        {
            if (mission.Faction != faction || mission.Closed && run.World.Day - mission.ClosedDay > 3) continue;
            if (mission.OfferedTo < 0 || mission.OfferedTo == run.HeroId
                || run.RulesCourt && faction == run.ViewFaction) return true;
        }
        return false;
    }

    private DoorChoice BoardDeparture(CampaignRun run, TownDirections trip)
    {
        bool en = Loc.IsEnglish;
        string town = run.RegionName(trip.To);
        string line = trip.Watch.HasValue
            ? en ? $"Guard the grain cart · {town} road" : $"{town} 길목의 구휼 수레를 지킨다"
            : en ? $"Follow the trader to {town} market" : $"장꾼을 따라 {town} 장터로 간다";
        string hint = trip.Watch.HasValue
            ? en ? "Decide at the milestone" : "길목에서 출전 결정"
            : en ? "Walk to the milestone" : "이정표까지 걷기";
        return new DoorChoice(line, null, () =>
        {
            _boardEdition = null;
            if (!JoinPostedGuide(trip)) DispatchChanged();
        }, hint);
    }

    private void ReadBoard()
    {
        GameAudio.Play("bookFlip2", -10f, 100);
        ClearWalk();
        _card!.Open(BoardCard, requirePointerMotion: true);
    }

    // The board shares the outdoor action card with the hall. A short
    // notice leaves the clock, the seal and the reader in view.
    private void PlaceStreetCard()
    {
        if (_card is not { } panel) return;
        Vector2 size = panel.Size;
        float left = 5f;
        float top = Mathf.Max(3f, Mathf.Min(HeaderHeight + 2f, Height - size.Y - 3f));
        if (!Inside && SpatialActive && _atBoard && ToView(_hero).Y < Height * .5f
            && size.Y < Height * .47f)
        {
            left = (Width - size.X) * .5f;
            top = Height - size.Y - 5f;
        }
        panel.Position = new Vector2(left, top).Round();
    }
}
