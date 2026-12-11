using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const int MaxNamedRoadRiders = 6;

    private readonly record struct RoadRider(Character Person, bool Returning, float EntryDistance)
    {
        public float Progress(CampaignWorld world)
        {
            // Match the contact rules, including revised arrival times and recorded pauses.
            float progress = Mathf.Clamp(world.RoadGreetingProgress(Person) / 1000f, FirstRoadPoint, LastRoadPoint);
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

            var rider = new RoadRider(person, returning, 0f);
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
        return RoadAt(rider.Progress(world)) + Vector2.Down * offset;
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

    private RoadPose RoadRiderPose(CampaignWorld world, RoadRider rider)
    {
        RoadPose pose = RoadTravellerPose(rider.Returning, rider.Progress(world));
        // A nightly camp freezes route progress without setting the manual halt flag.
        bool moving = MapWalkDistance.ShouldWalkOnLand(pose.Moving, world.IsHalted(rider.Person),
            world.RoadRestUntil(rider.Person).HasValue);
        return pose with { Moving = moving };
    }

    private void DrawRoadRider(RoadRider rider, CampaignWorld world, Vector2 screen)
    {
        RoadPose pose = RoadRiderPose(world, rider);
        var (sheet, source) = RoadRiderArt(world, rider, pose);
        if (sheet is null)
        {
            return;
        }

        WorldContactShadow.Draw(this, screen, PersonScale);
        if (pose.Left)
        {
            source = new Rect2(source.Position.X + source.Size.X, source.Position.Y, -source.Size.X, source.Size.Y);
        }

        Rect2 dest = PersonDestination(screen);
        DrawTextureRectRegion(sheet, dest, source);
    }

    private RoadRider? NearbyRoadRider(CampaignWorld world)
    {
        RoadRider? closest = null;
        float best = RoadRiderPicking.ReachSquared;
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
        if (_run is not { } run || run.Hero is not { } hero || InteractionOpen)
        {
            return false;
        }

        CampaignWorld world = run.World;
        RoadRider? selected = null;
        float bestDepth = float.PositiveInfinity;
        foreach (RoadRider rider in _roadRiders)
        {
            if (!StillOnThisRoad(rider, world))
            {
                continue;
            }

            Vector2 feet = RoadRiderFeet(rider, world);
            float distance = feet.DistanceSquaredTo(_hero);
            if (!RoadRiderPicking.CanReach(distance))
            {
                continue;
            }

            // Flat riders draw in increasing feet Y; spatial billboards return camera depth.
            float depth = -feet.Y;
            bool hit = SpatialActive
                ? _spatial!.TrySpritePixel(pointer, feet, Vector2.One * PersonSize,
                    PersonSpriteOffset * PersonScale, out Vector2 pixel, out depth) &&
                    pixel.X > 9f * PersonScale && pixel.X < 31f * PersonScale && pixel.Y > 5f * PersonScale
                : new Rect2(feet - _camera - new Vector2(10f, 32f) * PersonScale,
                    new Vector2(20f, 35f) * PersonScale).HasPoint(pointer);
            if (RoadRiderPicking.PreferHit(hit, distance, depth, bestDepth))
            {
                selected = rider;
                bestDepth = depth;
            }
        }

        // Recheck the actual rider's available action; never substitute another person.
        return selected is { } target && UseRoadRider(run, hero, target.Person);
    }

    private bool UseRoadRider(CampaignRun run, Character hero, Character rider)
    {
        if (HasRoadRiderConversation(run.World, hero, rider))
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

    private static bool HasRoadRiderConversation(CampaignWorld world, Character hero, Character rider) =>
        world.QuoteSiblingReunionOnRoad(hero, rider).HasValue
        || world.QuoteRoadFoodRepayment(hero, rider).HasValue || world.QuoteRoadFoodGift(hero, rider).HasValue
        || world.QuoteRoadGuideReunion(hero, rider).HasValue;

    private void StageNearbyRiderCaption(Vector2 offset, CampaignWorld world)
    {
        if (InteractionOpen || _postcardFrame || NearbyRoadRider(world) is not { } near
            || (_fieldActionCaption is { Visible: true } && _roadActionRider == near.Person.Id))
        {
            return;
        }

        Vector2 feet = FieldPoint(RoadRiderFeet(near, world), offset);
        StageRoadsideCaption(near.Person.Shown(), feet - new Vector2(0f, (PersonAtlasSize - 3f) * PersonScale), UiPalette.Cream,
            RoadsideCaptionPriority.Rider);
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

            RoadPose pose = RoadRiderPose(world, rider);
            var (sheet, source) = RoadRiderArt(world, rider, pose);
            if (sheet is not null)
            {
                view.AddContact(feet, field: true, scale: PersonScale);
                view.AddSprite(sheet, source, feet, PersonSpriteOffset, tint, pose.Left, pixelSize: PersonScale);
            }
        }
    }
}
