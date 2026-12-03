using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const int MaxNamedRoadRiders = 6;
    private const float RiderNameReach = 32f;

    private readonly record struct RoadRider(Character Person, bool Returning, int Arrive, int Duration, float EntryDistance)
    {
        public float Progress(int tick)
        {
            float progress = Mathf.Clamp(1f - (Arrive - tick) / (float)Duration, FirstRoadPoint, LastRoadPoint);
            return Returning ? 1f - progress : progress;
        }
    }

    private readonly List<RoadRider> _roadRiders = new(MaxNamedRoadRiders);
    private CampaignWorld? _riderWorld;
    private int _riderHour = -1;
    private int _riderHeroId = -1;
    private int _riderFrom = -1;
    private int _riderTo = -1;
    private int? _roadActionRider;

    private bool StillOnThisRoad(RoadRider rider, CampaignWorld world) =>
        rider.Person.Region == (rider.Returning ? _wayTo : _wayFrom) &&
        rider.Person.TravelTo == (rider.Returning ? _wayFrom : _wayTo) &&
        world.MayTravel(rider.Person);

    private void RefreshRoadRiders(CampaignWorld world, Character hero)
    {
        if (_waySea)
        {
            _roadRiders.Clear();
            _riderHour = -1;
            _riderWorld = null;
            return;
        }

        int hour = world.Tick / CampaignWorld.TicksPerHour;
        if (_riderWorld == world && _riderHour == hour && _riderHeroId == hero.Id && _riderFrom == _wayFrom && _riderTo == _wayTo)
        {
            return;
        }

        _riderWorld = world;
        _riderHour = hour;
        _riderHeroId = hero.Id;
        _riderFrom = _wayFrom;
        _riderTo = _wayTo;
        _roadRiders.Clear();
        foreach (Character person in world.People)
        {
            bool returning = person.Region == _wayTo && person.TravelTo == _wayFrom;
            if ((!returning && (person.Region != _wayFrom || person.TravelTo != _wayTo)) ||
                person == hero || !world.MayTravel(person))
            {
                continue;
            }

            int duration = Math.Max(1, world.TravelTicks(person.Region, person.TravelTo));
            var rider = new RoadRider(person, returning, person.ArriveTick, duration, 0f);
            int insert = _roadRiders.Count;
            float distance = RoadRiderFeet(rider, world).DistanceSquaredTo(_hero);
            while (insert > 0 && distance < _roadRiders[insert - 1].EntryDistance)
            {
                insert--;
            }

            if (insert >= MaxNamedRoadRiders)
            {
                continue;
            }

            if (_roadRiders.Count == MaxNamedRoadRiders)
            {
                _roadRiders.RemoveAt(MaxNamedRoadRiders - 1);
            }

            _roadRiders.Insert(insert, rider with { EntryDistance = distance });
        }
    }

    private Vector2 RoadRiderFeet(RoadRider rider, CampaignWorld world)
    {
        float offset = (rider.Returning ? -1f : 1f) * (10f + rider.Person.Id % 4 * 2f);
        return RoadAt(rider.Progress(world.Tick)) + Vector2.Down * offset;
    }

    private void AddRoadRiderDrawables(List<(float Y, Action Draw)> order, Vector2 offset, CampaignWorld world)
    {
        if (SpatialActive)
        {
            return;
        }
        foreach (RoadRider rider in _roadRiders)
        {
            if (!StillOnThisRoad(rider, world))
            {
                continue;
            }

            Vector2 feet = RoadRiderFeet(rider, world);
            if (InView(feet, 60))
            {
                order.Add((feet.Y, () => DrawRoadRider(rider, world, feet + offset)));
            }
        }
    }

    private (ImageTexture? Sheet, Rect2 Source) RoadRiderArt(CampaignWorld world, RoadRider rider, RoadPose pose)
    {
        Character person = rider.Person;
        bool female = person.Sex == Sex.Female;
        int look = _sprites?.FolkLookFor(female, person.Id) ?? -1;
        if (_sprites is { } sprites &&
            look >= 0 && look < sprites.FolkLooks.Count)
        {
            var art = RoadFolkFrame(person.Culture, sprites.FolkLooks[look].Id, pose.Rear,
                pose.Walked, person.Id, female, pose.Moving);
            if (art.Sheet is not null)
            {
                return art;
            }
        }

        return FieldPersonArt(world, person.Culture, person, pose.Walked, pose.Moving, pose.Rear);
    }

    private void DrawRoadRider(RoadRider rider, CampaignWorld world, Vector2 screen)
    {
        RoadPose pose = RoadTravellerPose(rider.Returning, rider.Progress(world.Tick));
        var (sheet, source) = RoadRiderArt(world, rider, pose);
        if (sheet is null)
        {
            return;
        }

        WorldContactShadow.Draw(this, screen);
        if (pose.Left)
        {
            source = new Rect2(source.Position.X + source.Size.X, source.Position.Y, -source.Size.X, source.Size.Y);
        }

        var dest = new Rect2(Mathf.Round(screen.X - SpriteSize / 2f), Mathf.Round(screen.Y - SpriteSize + 3), SpriteSize, SpriteSize);
        DrawTextureRectRegion(sheet, dest, source);
    }

    private RoadRider? NearbyRoadRider(CampaignWorld world)
    {
        RoadRider? closest = null;
        float best = RiderNameReach * RiderNameReach;
        foreach (RoadRider rider in _roadRiders)
        {
            if (!StillOnThisRoad(rider, world))
            {
                continue;
            }

            Vector2 at = RoadRiderFeet(rider, world);
            float distance = at.DistanceSquaredTo(_hero);
            if (distance < best)
            {
                closest = rider;
                best = distance;
            }
        }

        return closest;
    }

    private bool ClickRoadRider(Vector2 pointer)
    {
        if (_run?.Hero is not { } hero || InteractionOpen || NearbyRoadRider(_run.World) is not { } rider)
        {
            return false;
        }

        Vector2 feet = RoadRiderFeet(rider, _run.World);
        bool hit = SpatialActive
            ? _spatial!.TrySpritePixel(pointer, feet, Vector2.One * SpriteSize,
                new Vector2(0f, 3f - SpriteSize / 2f), out Vector2 pixel, out _) &&
                pixel.X is > 9f and < 31f && pixel.Y > 5f
            : new Rect2(feet - _camera - new Vector2(10f, 32f), new Vector2(20f, 35f)).HasPoint(pointer);
        return hit && UseRoadRider(_run, hero, rider.Person);
    }

    private bool UseRoadRider(CampaignRun run, Character hero, Character rider)
    {
        if (run.World.QuoteRoadFoodGift(hero, rider) is not null)
        {
            OpenRoadCard(rider: rider.Id);
            return true;
        }

        if (run.World.QuoteRoadGreeting(hero, rider) is not { } greeting)
        {
            return false;
        }

        run.GreetRoadRider(greeting);
        return true;
    }

    private void DrawNearbyRiderName(Vector2 offset, CampaignWorld world)
    {
        if (InteractionOpen || _postcardFrame || NearbyRoadRider(world) is not { } near
            || (_fieldActionCaption is { Visible: true } && _roadActionRider == near.Person.Id))
        {
            return;
        }

        Vector2 feet = RoadRiderFeet(near, world);
        string name = near.Person.Shown();
        Vector2 measure = PixelFont.Small.GetStringSize(name, HorizontalAlignment.Left, -1, PixelFont.SmallSize);
        Vector2 text = (FieldPoint(feet, offset) - new Vector2(measure.X / 2f, SpriteSize + 1)).Round();
        var bounds = new Rect2(text - new Vector2(4f, measure.Y - 1f), measure + new Vector2(8f, 5f));
        if (FieldActionOverlaps(bounds))
        {
            return;
        }
        DrawRect(bounds, new Color(0.05f, 0.045f, 0.06f, 0.85f));
        DrawString(PixelFont.Small, text, name, HorizontalAlignment.Left, -1, PixelFont.SmallSize, UiPalette.Cream);
    }

    private void StageRoadRiders(TownSpatialView view, CampaignWorld world, Color tint)
    {
        foreach (RoadRider rider in _roadRiders)
        {
            if (!StillOnThisRoad(rider, world))
            {
                continue;
            }

            Vector2 feet = RoadRiderFeet(rider, world);
            if (!InView(feet, 60))
            {
                continue;
            }

            RoadPose pose = RoadTravellerPose(rider.Returning, rider.Progress(world.Tick));
            var (sheet, source) = RoadRiderArt(world, rider, pose);
            if (sheet is not null)
            {
                view.AddContact(feet, field: true);
                view.AddSprite(sheet, source, feet, new Vector2(0f, 3f - SpriteSize / 2f), tint, pose.Left);
            }
        }
    }
}
