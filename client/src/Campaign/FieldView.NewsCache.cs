using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static readonly ContentId DigCache = ContentId.Parse("core:activity/dig_cache");
    private Vector2? _cacheMark;
    private int _cacheRequest = -1;

    // The existing rumour owns the dig, including its time cost, roll and
    // depletion on failure. A field never rolls a second location or reward.
    private Vector2? CacheMark => _cacheMark is { } mark && !Peek && !JourneyHeader
        && _run is { Hero: { IsAlive: true, TravelTo: < 0 } hero } run
        && run.World.LocationOf(hero) == _region && run.World.LifeOf(hero.Id)?.CacheRegion == _region
        ? mark : null;

    private bool AtCache => CacheMark is { } mark && _hero.DistanceSquaredTo(mark) < Reach * Reach
        && _nearExit == null && _nearSite == null && !_nearGate && _walkTo == null;

    private void PlaceCacheMark(CampaignWorld world)
    {
        _cacheMark = null;
        _cacheRequest = -1;
        if (_sea || _run is not { } run || world.LifeOf(run.HeroId)?.CacheRegion != _region
            || !run.Content.TryGetActivity(DigCache, out _)) return;

        // Resolve after the ordinary layout, so even trees and walkable cells
        // stay identical with or without a lead. Leave room for the digger.
        var entry = _hasTown ? _gate + Vector2.Down * 18f : _townAt;
        foreach (int radius in new[] { 84, 65, 102, 46 })
        for (int side = 0; side < 10; side++)
        {
            float angle = Mathf.Pi * (.1f + .1f * ((side + _region) % 10));
            var at = entry + Vector2.FromAngle(angle) * radius;
            Vector2 step = CacheApproach(at);
            if (NearRoad(at, 13f) || IsWater(at) || !Walkable(at)
                || !CanWalkStraight(entry, step) || !CanWalkStraight(step, at)
                || _sites.Exists(s => s.Feet.DistanceTo(step) <= Reach + s.Hit.Size.X / 3)
                || _exits.Exists(e => e.Point.DistanceTo(step) < Reach)
                || _decor.Exists(d => d.Feet.DistanceTo(at) < 18f)
                || _rackFeet is { } rack && rack.DistanceTo(step) < 34f) continue;
            _cacheMark = at;
            return;
        }
    }

    private static Vector2 CacheApproach(Vector2 at) => at + new Vector2(-14f, 6f);

    private void WalkToCache(Vector2 at)
    {
        if (!WalkToFieldPoint(CacheApproach(at), () => _onTownRoad = false)) return;
        _onTownRoad = true;
        LightPlannedWalk();
    }

    private bool ClickCache(Vector2 click)
    {
        if (CacheMark is not { } mark || LocalFieldHero == null || InteractionOpen) return false;
        Vector2? lid = SpatialActive ? _spatial!.CacheMarkPoint : mark - _camera + Vector2.Up * 4f;
        Vector2? bird = SpatialActive ? _spatial!.WaySwallowPoint : mark - _camera + Vector2.Up * 20f;
        if (!(lid?.DistanceSquaredTo(click) < 13 * 13)
            && !(_guide == null && bird?.DistanceSquaredTo(click) < 11 * 11)) return false;
        if (AtCache) DigAtMark();
        else WalkToCache(mark);
        return true;
    }

    private string? CachePrompt()
    {
        if (_run is not { } run || LocalFieldHero is not { } hero
            || !run.Content.TryGetActivity(DigCache, out var dig) || dig == null) return null;
        string? reason = run.World.ActivityObstacle(hero, dig);
        if (reason == "busy" && run.World.LifeOf(hero.Id) is { } life && life.BusyUntil > run.World.Tick)
        {
            string wait = TimeText.Duration(life.BusyUntil - run.World.Tick);
            return Loc.IsEnglish ? $"Dig in {wait}" : $"{wait} 뒤에 발굴 가능";
        }
        if (reason != null) return LifeText.Obstacle(reason);
        return Loc.IsEnglish ? $"E {dig.Names.Local()} · {dig.Hours}h" : $"E {dig.Names.Local()} · {dig.Hours}시간";
    }

    private void DigAtMark()
    {
        if (!AtCache || _run is not { } run || LocalFieldHero is not { } hero
            || !run.Content.TryGetActivity(DigCache, out var dig) || dig == null) return;
        if (run.World.ActivityObstacle(hero, dig) != null) return;
        if (_cacheRequest == run.World.Tick) return;
        _cacheRequest = run.World.Tick;
        run.DoActivity(dig.Id);
        StepPausedField(run);
    }

    private void CheckDig(CampaignWorld world)
    {
        if (_cacheRequest < 0 || world.Tick <= _cacheRequest || _run == null) return;
        var notes = world.LifeNotes;
        for (int i = notes.Count - 1; i >= 0 && notes[i].Tick >= _cacheRequest; i--)
        {
            LifeNote note = notes[i];
            if (note.Kind != LifeNoteKind.Activity || note.Person != _run.HeroId || note.Region != _region
                || (uint)note.Def >= world.ActivityList.Count || world.ActivityList[note.Def].Id != DigCache) continue;
            _fieldReceipt = LifeText.Note(_run, note);
            if (note.Success) GameAudio.PlayOneOf("handleCoins", 2, -4f, 300);
            else GameAudio.Play("open_001", -9f, 150);
            ClearDirections();
            break;
        }
        _cacheRequest = -1;
    }

    private void DrawFlatCache(Vector2 offset)
    {
        if (SpatialActive || CacheMark is not { } at) return;
        Vector2 p = (at + offset).Round();
        WorldContactShadow.Draw(this, p, .85f);
        DrawRect(new Rect2(p.X - 8, p.Y - 4, 16, 6), new Color("#583725"));
        DrawRect(new Rect2(p.X - 5, p.Y - 6, 10, 4), new Color("#bc8056"));
        DrawRect(new Rect2(p.X + 1, p.Y - 7, 2, 6), UiPalette.GoldHi);
        if (_guide == null) DrawPaperSwallow(p + Vector2.Up * 20f, 0f, true);
    }
}
