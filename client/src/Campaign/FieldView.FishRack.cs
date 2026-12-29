using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static readonly ContentId FreshFish = ContentId.Parse("core:commodity/fish");
    private static readonly ContentId SaltingSalt = ContentId.Parse("core:commodity/salt");
    private Vector2? _rackFeet;
    private FieldCaption? _rackCaption;
    private (FishRack Batch, int Pickup)? _rackQuote;
    private float? _hangingSince;
    private int _rackTotal;
    private int _freshOnLine;
    private int _curedOnLine;
    private Vector2 _salterFeet;
    private float _salterStride;
    private Vector2 _salterFacing;
    private bool _salterMoving;

    private bool CanSeekRack => _rackFeet.HasValue && LocalFieldHero is { TravelTo: < 0 }
        && _archive == null && _grain == null && _vein == null && _sealScene == null && !AtPotWithLetter;
    private bool BesideRack => CanSeekRack && !_nearGate && _hero.DistanceSquaredTo(_rackFeet!.Value) < Reach * Reach;

    private static int FreshCatch(CampaignWorld world, Character hero) =>
        world.WayfarerOf(hero.Id) is { } bag && world.CommodityIndexOf(FreshFish) is int c and >= 0
            ? bag.Satchel[c] : 0;

    // Stay by the wall and out of the through lane. No new random draws in the regional layout.
    private void PlaceFishRack(CampaignWorld world)
    {
        if (!_hasTown || world.CityAt(_region) == null) return;
        foreach (float x in new[] { 52f, -52f, 71f, -71f, 40f, -40f })
        {
            var at = _gate + new Vector2(x, 12f);
            var step = RackStep(at);
            if (_sites.Exists(s => s.Feet.DistanceTo(step) < Reach + s.Hit.Size.X / 3)
                || _exits.Exists(e => e.Point.DistanceTo(step) < 20f)
                || NearRoad(at, 17f) || !CanWalkStraight(at - Vector2.Right * 17, at + Vector2.Right * 17)
                || !CanWalkStraight(_gate + Vector2.Down * 18, step) || !Walkable(at + new Vector2(19f, 6f)))
                continue;
            _rackFeet = at;
            _salterFeet = at + new Vector2(19f, 7f);
            _solid.Add(new Rect2(at - new Vector2(16, 4), new Vector2(32, 9)));
            break;
        }
    }

    // Placement, the field click and the walk back through the arch
    // must agree, even on a bank with just one walkable approach.
    internal static Vector2 RackStep(Vector2 rack) => rack + new Vector2(-11f, 14f);

    private void ApproachRack()
    {
        if (_rackFeet is { } at && !BesideRack) WalkToFieldPoint(RackStep(at));
    }

    private Vector2 RackPoint(Vector2 at, float height) => SpatialActive
        ? _spatial!.RackPoint(at, height) : at - _camera - Vector2.Down * height;

    private Rect2 RackBodyBounds(Vector2 at)
    {
        var area = new Rect2(RackPoint(at, 0), Vector2.Zero);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 post = at + Vector2.Right * side * 15f;
            area = area.Expand(RackPoint(post, 0)).Expand(RackPoint(post, 24f));
        }
        return area.Grow(3f);
    }

    private bool ClickFishRack(Vector2 click)
    {
        if (!CanSeekRack || _rackFeet is not { } at) return false;
        if (!RackBodyBounds(at).HasPoint(click) && !RackSignBounds().HasPoint(click)
            && RackPoint(_salterFeet, 9f).DistanceSquaredTo(click) > 10f * 10f) return false;
        if (BesideRack && _nearSite == null && _nearExit == null) UseRack();
        else ApproachRack();
        return true;
    }

    private Rect2 RackSignBounds()
    {
        if (!CanSeekRack || BesideRack || _rackFeet is not { } at || _hero.DistanceSquaredTo(at) > 94f * 94f
            || _run?.Hero is not { } hero || _run.World.FishRackOf(hero.Id)?.Region != _region
                && FreshCatch(_run.World, hero) == 0) return default;
        string name = Loc.T("R  건조대");
        if (_rackCaption is not { } caption || caption.Language != Loc.Language)
        {
            _rackCaption?.Line.Dispose();
            _rackCaption = caption = ShapeFieldCaption(name, Loc.Language, PixelFont.Bold, UiTheme.JourneyLandmarkSize);
        }
        Rect2 bounds = FieldTagBounds(caption, RackPoint(at, 31f));
        return FieldActionOverlaps(bounds) ? default : bounds;
    }

    private void DrawRackSign()
    {
        Rect2 bounds = RackSignBounds();
        if (bounds.HasArea()) DrawFieldTag(_rackCaption!, bounds, new Color("#ffdc8c"));
    }

    private string RackPrompt()
    {
        var run = _run!;
        var world = run.World;
        Character hero = run.Hero!;
        if (world.FishRackOf(hero.Id) is { } rack)
        {
            if (rack.Region != _region) return Loc.F("맡긴 생선은 {0} 성문에 있다.", run.RegionName(rack.Region));
            if (world.Tick < rack.ReadyTick)
                return world.Day == rack.Day ? Loc.F("{0}마리 말리는 중  내일 아침 6시", rack.Units)
                                            : Loc.F("{0}마리 말리는 중  오늘 아침 6시", rack.Units);
            int meals = world.FishRackPickup(hero);
            if (meals > 0)
            {
                _rackQuote = (rack, meals);
                return Loc.F("E 말린 생선 {0}개 중 {1}개 챙기기", rack.Units, meals);
            }
            if (world.DailyOf(hero.Id)?.Rations >= CampaignWorld.MaxRations)
                return Loc.F("가방이 가득 찼다. {0}개는 여기 맡겨 두자.", rack.Units);
            return Loc.T("지금은 건조대에서 일할 수 없다.");
        }
        if (world.FishRackFor(hero) is { } offer)
        {
            _rackQuote = (offer, 0);
            return Loc.F("E 생선 {0}마리 맡기기 (은 {1})", offer.Units, CampaignWorld.FishRackFee)
                + "\n" + Loc.F("내일 6시  비상식량 {0}개", offer.Units);
        }
        if (FreshCatch(world, hero) == 0) return Loc.T("“생선을 가져오면 밤새 말려 줄게요.”");
        if (hero.Silver < CampaignWorld.FishRackFee) return Loc.T("“소금값으로 은 한 냥이 들어요.”");
        if (world.CommodityIndexOf(SaltingSalt) is int salt and >= 0 && world.CityAt(_region)!.Stock[salt] < 1000)
            return Loc.T("“마을에 소금이 동났어요.”");
        return Loc.T("지금은 건조대에서 일할 수 없다.");
    }

    private void UseRack()
    {
        // Recheck the precise price, day and portion the player saw before spending anything.
        if (_rackQuote is not { } quoted || _fieldActionCaption is not { Visible: true }) return;
        _rackQuote = null;
        var run = _run!;
        bool taking = quoted.Pickup > 0;
        if ((taking && run.World.FishRackPickup(run.Hero!) != quoted.Pickup)
            || !run.TradeAtRack(quoted.Batch, taking))
        {
            Toast(Loc.T("거래가 성사되지 않았다. 다시 살펴보자."));
            return;
        }
        CancelFieldWalk();
        if (taking)
        {
            GameAudio.Play("open_001", -8f, 100);
            Toast(Loc.F("말린 생선으로 비상식량 {0}개를 챙겼다.", quoted.Pickup));
        }
        else
        {
            GameAudio.PlayOneOf("handleCoins", 2, -7f, 100);
            _hangingSince = _time;
        }
    }

    // Only the handoff is animated. On a return visit (including F5), reconstruct every peg from the order.
    private bool TendFishRack(CampaignWorld world, Character hero, float delta)
    {
        if (_way >= 0 || _rackFeet is not { } at) return false;
        FishRack? rack = world.FishRackOf(hero.Id);
        _rackTotal = rack?.Region == _region ? rack.Value.Units : 0;
        bool ready = _rackTotal > 0 && world.Tick >= rack!.Value.ReadyTick;
        int previous = _freshOnLine;
        _freshOnLine = ready ? 0 : _rackTotal;
        _curedOnLine = ready ? _rackTotal : 0;
        Vector2 before = _salterFeet;
        Vector2 lamp = at + new Vector2(19f, 7f);
        bool wasMoving = _salterMoving;
        if (_hangingSince is float start)
        {
            float elapsed = _time - start;
            float duration = 0.33f * _rackTotal + 0.42f;
            if (!UiFx.Still && !ready && _rackTotal > 0 && elapsed < duration)
            {
                _salterFeet = lamp.Lerp(at + new Vector2(-11f, 7f), elapsed / duration);
                _salterFacing = Vector2.Up;
                _freshOnLine = Math.Clamp((int)((elapsed - 0.06f) / 0.33f), 0, _rackTotal);
                if (_freshOnLine > previous && InView(at, 24f)) GameAudio.Play("drop_001", -15f, 125);
            }
            else _hangingSince = null;
        }
        if (_hangingSince == null)
        {
            // Only a customer with food space gets met on the path. A salter who cannot
            // hand over a meal stays under the lamp, leaving the rest on the line.
            bool greet = ready && _hero.DistanceSquaredTo(at) < 56f * 56f && world.FishRackPickup(hero) > 0;
            Vector2 target = greet ? at + new Vector2(6f, 20f) : lamp;
            Vector2 to = target - before;
            _salterFeet = UiFx.Still ? target : before.MoveToward(target, 34f * delta);
            _salterFacing = !target.IsEqualApprox(_salterFeet) ? to.Normalized()
                : greet ? (_hero - target).Normalized() : Vector2.Left;
        }
        _salterMoving = !UiFx.Still && !_salterFeet.IsEqualApprox(before);
        _salterStride = _salterMoving ? _salterStride + before.DistanceTo(_salterFeet) : 0f;
        return wasMoving || _salterMoving || _hangingSince != null;
    }

    private void StageFishRack(TownSpatialView view, CampaignWorld world, Color tint)
    {
        if (_way >= 0 || _rackFeet is not { } at) return;
        view.ShowFishRack(at, _freshOnLine, _curedOnLine, _rackTotal);
        if (!InView(at, 72f)) return;
        if (world.IsNight) tint = tint.Lerp(new Color("#ffe0b2"), 0.4f);
        Vector2 facing = FieldScreenDirection(_salterFacing);
        var (sheet, frame) = RoadFolkFrame(world.RegionData(_region).Culture, "merchant",
            facing.Y < -0.1f, _salterStride, _region, female: true, moving: _salterMoving);
        if (sheet is null) return;
        view.AddContact(_salterFeet, field: true, scale: PersonScale);
        view.AddSprite(sheet, frame, _salterFeet, PersonSpriteOffset, tint, facing.X < -0.1f, pixelSize: PersonScale);
    }

    private void OrderFlatRack(List<(float Y, Action Draw)> order)
    {
        if (SpatialActive || _way >= 0 || _rackFeet is not { } at || !InView(at, 72f)) return;
        order.Add((at.Y, () => DrawFlatFishRack(at - _camera, _freshOnLine, _curedOnLine, _rackTotal)));
        order.Add((_salterFeet.Y, () => DrawFolk(_run!.World.RegionData(_region).Culture, "merchant",
            _salterFeet - _camera, _salterFacing.X < -0.1f, _salterFacing.Y < -0.1f,
            _salterStride, _region, female: true, moving: _salterMoving)));
    }
}
