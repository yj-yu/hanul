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

    private readonly record struct RoadRider(Character Person, bool Returning, float EntryDistance, bool Shared)
    {
        public float Progress(CampaignWorld world)
        {
            // Match the contact rules, including revised arrival times and recorded pauses.
            float progress = world.RoadGreetingProgress(Person) / 1000f;
            progress = Shared ? Mathf.Lerp(.012f, .988f, progress) : Mathf.Clamp(progress, FirstRoadPoint, LastRoadPoint);
            return Returning ? 1f - progress : progress;
        }
    }

    private readonly List<RoadRider> _roadRiders = new(MaxNamedRoadRiders);
    private CampaignWorld? _riderWorld;
    private int _riderHour = -1;
    private int _riderHeroId = -1;
    private Vector2[]? _riderLane;
    private int? _roadActionRider;

    private bool StillOnThisRoad(RoadRider rider, CampaignWorld world) =>
        rider.Person.Region == (rider.Returning ? _wayTo : _wayFrom) &&
        rider.Person.TravelTo == (rider.Returning ? _wayFrom : _wayTo) &&
        (rider.Shared ? _run?.Hero is { } hero && world.SharedGateRoad(hero, rider.Person) : world.MayTravel(rider.Person));

    private void RefreshRoadRiders(CampaignWorld world, Character hero)
    {
        if (_wayCliffDetour)
        {
            _roadRiders.Clear();
            _riderHour = -1;
            _riderWorld = null;
            return;
        }

        int hour = world.Tick / CampaignWorld.TicksPerHour;
        if (_riderWorld == world && _riderHour == hour && _riderHeroId == hero.Id && _riderLane == _wayRoad)
        {
            return;
        }

        _riderWorld = world;
        _riderHour = hour;
        _riderHeroId = hero.Id;
        _riderLane = _wayRoad;
        _roadRiders.Clear();
        foreach (Character person in world.People)
        {
            bool returning = person.Region == _wayTo && person.TravelTo == _wayFrom;
            if ((!returning && (person.Region != _wayFrom || person.TravelTo != _wayTo)) ||
                person == hero || !world.MayTravel(person))
            {
                continue;
            }

            bool shared = world.SharedGateRoad(hero, person);
            if (_waySea && !shared) continue;
            var rider = new RoadRider(person, returning, 0f, shared);
            int insert = _roadRiders.Count;
            // Reserve the first slot for the person who actually left the gate
            // with us, even on a crowded road. Proximity still uses real feet.
            float distance = shared ? -1f : RoadRiderFeet(rider, world).DistanceSquaredTo(_hero);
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
        if (rider.Shared)
        {
            // The usual two-percent inset can put a fellow traveller beyond
            // greeting range on the first step. Use the shore's inland edge
            // and narrow the lane on ledges or at the bridge, never the water.
            if (_tideFork != null) return TideGuideFeet(rider.Progress(world));
            Vector2 centre = RoadAt(rider.Progress(world));
            for (int gap = 18; gap > 0; gap -= 6)
            {
                Vector2 side = centre + Vector2.Up * gap;
                if (Walkable(side) && !InMud(side)) return side;
            }
            return centre;
        }
        float offset = (rider.Returning != _reverseFord ? -1f : 1f) * (10f + rider.Person.Id % 4 * 2f);
        return RoadAt(rider.Progress(world)) + Vector2.Down * offset;
    }

    private void AddRoadRiderDrawables(List<(float Y, Action Draw)> order, Vector2 offset, CampaignWorld world)
    {
        if (SpatialActive)
        {
            return;
        }
        OrderTraveller(order);
        foreach (RoadRider rider in _roadRiders)
        {
            if (rider.Shared || !StillOnThisRoad(rider, world))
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

    private (ImageTexture? Sheet, Rect2 Source) RoadWalkerArt(CampaignWorld world, Character person, RoadPose pose)
    {
        var art = NamedWalkerArt(person, pose.Rear, pose.Walked, pose.Moving);
        return art.Sheet != null ? art : FieldPersonArt(world, person.Culture, person, pose.Walked, pose.Moving, pose.Rear);
    }

    private (ImageTexture? Sheet, Rect2 Source) NamedWalkerArt(Character person, bool rear, float walked, bool moving)
    {
        bool female = person.Sex == Sex.Female;
        int look = _sprites?.FolkLookFor(female, person.Id) ?? -1;
        if (_sprites is { } sprites &&
            look >= 0 && look < sprites.FolkLooks.Count)
        {
            return RoadFolkFrame(person.Culture, sprites.FolkLooks[look].Id, rear, walked, person.Id, female, moving);
        }
        return default;
    }

    private RoadPose RoadRiderPose(CampaignWorld world, RoadRider rider)
    {
        float progress = rider.Progress(world);
        if (rider.Shared && _tideFork != null)
        {
            var tangent = TideGuideFeet(progress + .005f) - TideGuideFeet(progress - .005f);
            var direction = FieldScreenDirection(tangent.Normalized());
            return new RoadPose(direction, direction.X < -.1f, direction.Y < -.1f, RoadDistance(progress),
                _run!.Time.Running && !UiFx.Still);
        }
        RoadPose pose = RoadTravellerPose(rider.Returning, progress);
        if (rider.Shared)
            pose = pose with { Moving = _run!.Time.Running && !UiFx.Still, Walked = RoadDistance(progress) };
        // A nightly camp freezes route progress without setting the manual halt flag.
        bool moving = MapWalkDistance.ShouldWalkOnLand(pose.Moving, world.IsHalted(rider.Person),
            world.RoadRestUntil(rider.Person).HasValue);
        return pose with { Moving = moving };
    }

    private void DrawRoadRider(RoadRider rider, CampaignWorld world, Vector2 screen)
    {
        DrawRoadWalker(world, rider.Person, RoadRiderPose(world, rider), screen);
    }

    private void DrawRoadWalker(CampaignWorld world, Character person, RoadPose pose, Vector2 screen)
    {
        var (sheet, source) = RoadWalkerArt(world, person, pose);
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
            if (rider.Shared) hit = HitsShownTraveller(pointer, rider.Person.Id, feet);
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
            if (rider.Shared || !StillOnThisRoad(rider, world))
            {
                continue;
            }

            Vector2 feet = RoadRiderFeet(rider, world);
            if (!InView(feet, 60))
            {
                continue;
            }

            RoadPose pose = RoadRiderPose(world, rider);
            var (sheet, source) = RoadWalkerArt(world, rider.Person, pose);
            if (sheet is not null)
            {
                view.AddContact(feet, field: true, scale: PersonScale);
                view.AddSprite(sheet, source, feet, PersonSpriteOffset, tint, pose.Left, pixelSize: PersonScale);
            }
        }
    }
}
