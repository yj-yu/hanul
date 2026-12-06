using Godot;
using Hanul.Shared.Presentation;

namespace Hanul.Client.Campaign;

/// <summary>
/// The town's animals: flocks of chickens pecking about the doorsteps, cats that sit and wash and now and then pad off,
/// dogs that trot the streets (and come over to sniff at the hero), and ox carts hauling hay or sacks along the streets.
/// They are scenery only; nothing in the world reads them. Drawn from the painted animals sheet.
/// </summary>
public partial class TownView
{
    private enum Beast
    {
        Chicken,
        Cat,
        Dog,
        Cart,
    }

    private static readonly FxArt? AnimalArt = FxArt.Load("animals");

    private readonly List<Critter> _critters = new();

    private void AnimalsIntoStreets()
    {
        _critters.Clear();
        if (AnimalArt is null || _plan is null || _run is null)
        {
            return;
        }

        int tier = _run.World.TownTier(_region);
        List<Vector2I> homes = HomeDoors();
        Vector2 Anywhere() => RandomStreetPoint(near: _rng.Next(2) == 0);

        // Chickens keep to a yard by a house door, a few to a flock and mostly of one colour.
        int flocks = Math.Min(2 + tier, Math.Max(1, homes.Count));
        for (int f = 0; f < flocks; f++)
        {
            Vector2 yard = homes.Count > 0 ? StreetNear(TileCentre(homes[_rng.Next(homes.Count)]), 1) : Anywhere();
            int coat = _rng.Next(2);
            int birds = 2 + _rng.Next(3);
            for (int b = 0; b < birds; b++)
            {
                _critters.Add(new Critter(Beast.Chicken, _rng.Next(5) == 0 ? 1 - coat : coat, yard)
                {
                    Position = StreetNear(yard, 1),
                    Phase = (float)_rng.NextDouble() * 4f,
                });
            }
        }

        for (int i = 0; i < 1 + tier; i++)
        {
            Vector2 at = Anywhere();
            _critters.Add(new Critter(Beast.Cat, _rng.Next(3), at) { Position = at, Wait = 2f + (float)_rng.NextDouble() * 8f, Phase = (float)_rng.NextDouble() * 4f });
        }

        for (int i = 0; i < 1 + tier / 2; i++)
        {
            Vector2 at = Anywhere();
            _critters.Add(new Critter(Beast.Dog, _rng.Next(3), at) { Position = at, Phase = (float)_rng.NextDouble() * 4f });
        }

        for (int i = 0; i < Math.Min(tier, 2); i++)
        {
            Vector2 at = RandomStreetPoint();
            _critters.Add(new Critter(Beast.Cart, _rng.Next(2), at) { Position = at, Wait = (float)_rng.NextDouble() * 4f });
        }
    }

    /// <summary>A street point within some tiles of a place, or the place itself when no street is near.</summary>
    private Vector2 StreetNear(Vector2 around, int tiles)
    {
        Vector2I centre = TileOf(around);
        for (int tries = 0; tries < 24; tries++)
        {
            int x = centre.X + _rng.Next(-tiles, tiles + 1);
            int y = centre.Y + _rng.Next(-tiles, tiles + 1);
            if (_plan!.InBounds(x, y) && _street[y * _plan.Width + x])
            {
                return TileCentre(new Vector2I(x, y)) + new Vector2(_rng.Next(-5, 6), _rng.Next(-3, 3));
            }
        }

        return around;
    }

    private void MoveAnimals(float delta)
    {
        bool night = Daylight.IsNight(Hour);
        foreach (Critter c in _critters)
        {
            c.Moving = false;
            if (c.Kind == Beast.Chicken && night)
            {
                continue;
            }

            if (c.Wait > 0)
            {
                c.Wait -= delta;
                continue;
            }

            if (c.Kind == Beast.Cart)
            {
                DriveCart(c, delta);
                continue;
            }

            if (c.Target is not { } target)
            {
                c.Target = NextSpot(c);
                continue;
            }

            Vector2 toward = target - c.Position;
            float remaining = toward.Length();
            if (remaining < 1f)
            {
                c.Target = null;
                c.Wait = c.Kind switch
                {
                    Beast.Chicken => 0.6f + (float)_rng.NextDouble() * 2.5f,
                    Beast.Cat => 4f + (float)_rng.NextDouble() * 10f,
                    _ => 1f + (float)_rng.NextDouble() * 3f,
                };
                continue;
            }

            float speed = c.WalkSpeed;
            float travel = Math.Min(speed * delta, remaining);
            Vector2 step = toward * (travel / remaining);
            if (travel > 0f)
            {
                c.FaceLeft = SceneryGait.FaceLeftAlong(toward.X, remaining, c.FaceLeft);
            }

            c.Position += step;
            c.RecordStep(step.Length());
        }
    }

    /// <summary>Where an animal goes next: a chicken about its yard, a cat a short way, a dog further or over to the hero.</summary>
    private Vector2 NextSpot(Critter c)
    {
        if (c.Kind == Beast.Dog && _hero.DistanceTo(c.Position) < 70f && _rng.Next(3) == 0)
        {
            return _hero + new Vector2(_rng.Next(2) == 0 ? -12 : 12, _rng.Next(-3, 4));
        }

        Vector2 spot = StreetNear(c.Home, c.Kind switch
        {
            Beast.Chicken => 1,
            Beast.Cat => 3,
            _ => 5,
        });
        if (c.Kind == Beast.Dog && _rng.Next(4) == 0)
        {
            c.Home = spot;
        }

        return spot;
    }

    /// <summary>A cart keeps to the streets, tile by tile, and stands a while wherever it unloads.</summary>
    private void DriveCart(Critter c, float delta)
    {
        if (c.Path.Count == 0)
        {
            c.Path = PathTo(TileOf(c.Position), TileOf(RandomStreetPoint()));
            c.Wait = 3f + (float)_rng.NextDouble() * 6f;
            return;
        }

        var budget = new WaypointTravelBudget(c.WalkSpeed * delta);
        // A tile centre is a waypoint, not an unloading stop. Carry unused movement
        // into the next tile in this same frame, without cutting across corners.
        while (c.Path.Count > 0 && budget.Remaining > 0f)
        {
            Vector2 target = TileCentre(c.Path[0]);
            Vector2 toward = target - c.Position;
            float distance = toward.Length();
            float travel = budget.Take(distance, out bool reached);
            if (travel > 0f)
            {
                Vector2 step = reached ? toward : toward * (travel / distance);
                c.FaceLeft = SceneryGait.FaceLeftAlong(toward.X, distance, c.FaceLeft);

                c.Position = reached ? target : c.Position + step;
                c.RecordStep(step.Length());
            }

            if (!reached)
            {
                break;
            }

            c.Path.RemoveAt(0);
        }
    }

    private void DrawCritter(Node2D canvas, Critter c)
    {
        FxArt art = AnimalArt!;
        string kind = c.Kind switch
        {
            Beast.Chicken => "chicken",
            Beast.Cat => "cat",
            Beast.Dog => "dog",
            _ => "oxcart",
        };
        bool walking = c.Moving || c.Kind == Beast.Cart;
        string name = $"{kind}{c.Coat}_{(walking ? "walk" : "idle")}";
        float animationTime = c.Moving
            ? SceneryGait.LoopSeconds(c.Walked, c.WalkSpeed, c.Phase, art.Duration(name))
            : _time + c.Phase;
        int frame = c.Kind == Beast.Cart && !c.Moving ? 0 : art.FrameAt(name, animationTime, loop: true);
        float half = c.Kind switch
        {
            Beast.Cart => 18f,
            Beast.Dog => 6f,
            Beast.Cat => 5f,
            _ => 4f,
        };
        canvas.DrawRect(new Rect2(c.Position.X - half, c.Position.Y - 1, half * 2, 2), Shadow);
        art.DrawStanding(canvas, name, frame, c.Position + new Vector2(0, 1), Colors.White, flip: c.FaceLeft);
    }

    private sealed class Critter
    {
        public Critter(Beast kind, int coat, Vector2 home)
        {
            Kind = kind;
            Coat = coat;
            Home = home;
        }

        public Beast Kind { get; }

        public int Coat { get; }

        /// <summary>Where the animal keeps to: a chicken's yard, a cat's corner, a dog's beat.</summary>
        public Vector2 Home { get; set; }

        public Vector2 Position { get; set; }

        public Vector2? Target { get; set; }

        public List<Vector2I> Path { get; set; } = new();

        public float Wait { get; set; }

        public float Phase { get; set; }

        public bool FaceLeft { get; set; }

        public bool Moving { get; set; }

        public double Walked { get; private set; }

        public float WalkSpeed => Kind switch
        {
            Beast.Chicken => 12f,
            Beast.Cat => 16f,
            Beast.Dog => 30f,
            _ => 14f,
        };

        public void RecordStep(float distance)
        {
            Walked += distance;
            Moving = distance > 0f;
        }
    }
}
