using System.Text.Json;
using System.Text.Json.Serialization;
using System.Linq;
using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The town the hero walks into: a pixel street laid out from the region (its size, its culture, whether it has a
/// harbour), the hero as a chibi sprite walked with WASD or the arrows, the people who stand in the region strolling
/// about, and a door prompt at every building. Walking into a door opens that place's doings in the town screen; the
/// tavern door opens the inn card first (a meal, a room, a bed). The view sits over the map frame and the map's own
/// clock keeps running underneath, so the day turns while the hero wanders.
/// </summary>
public partial class TownView : Node2D
{
    public const int Width = 492;
    public const int Height = 234;
    private const int Tile = 16;
    private const float HeroSpeed = 44f;
    private const float NpcSpeed = 14f;
    private const int SpriteSize = 24;
    private const int StreetTop = 104;
    private const int StreetBottom = 136;
    private static readonly Color Night = new("#5a5e9a");
    private static readonly Color Glow = new(1f, 0.78f, 0.45f, 0.35f);
    private static readonly Color Shadow = new(0f, 0f, 0f, 0.28f);

    private readonly List<Placed> _placed = new();
    private readonly List<Npc> _npcs = new();
    private Npc? _hoverNpc;
    private readonly List<Label> _signs = new();
    private CampaignRun? _run;
    private UnitSprites? _sprites;
    private TownArt? _art;
    private static GroundArt? _groundArt;
    private ImageTexture? _ground;
    private int _region = -1;
    private Vector2 _hero;
    private bool _faceLeft;
    private float _walked;
    private bool _moving;
    private Vector2? _walkTo;
    private Placed? _pendingDoor;
    private Npc? _pendingNpc;
    private float _stuck;
    private Placed? _atDoor;
    private Npc? _nearNpc;
    private Label? _prompt;
    private Label? _footer;
    private Label? _nameTag;
    private Panel? _inn;
    private Label? _innTitle;
    private Label? _innBody;
    private Label? _innNotice;
    private DoorCard? _card;
    private double _noticeLeft;
    private float _time;
    private Random _rng = new(1);

    /// <summary>Raised with the venue when the hero steps through a door; the scene opens the town screen on it.</summary>
    public event Action<string>? VenueEntered;

    /// <summary>Raised when the hero speaks to someone in the street; the scene opens the people page.</summary>
    public event Action<int>? PersonMet;

    /// <summary>Raised when the hero walks out of town.</summary>
    public event Action? Left;

    public bool Active { get; private set; }

    public bool InnOpen => _inn is { Visible: true } || _card is { Visible: true };

    /// <summary>The card a door opens (office, barracks…); the scene fills it with <see cref="DoorCard.Open"/>.</summary>
    public DoorCard Card => _card!;

    public int Region => _region;

    public override void _Ready()
    {
        ZIndex = 2;
        _prompt = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, new Vector2(160, 12), UiPalette.GoldHi, HorizontalAlignment.Center);
        _prompt.Visible = false;
        AddChild(_prompt);
        _nameTag = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, new Vector2(120, 12), UiPalette.Cream, HorizontalAlignment.Center);
        _nameTag.Visible = false;
        AddChild(_nameTag);
        var band = new ColorRect { Position = new Vector2(0, Height - 14), Size = new Vector2(Width, 14), Color = new Color(0.05f, 0.04f, 0.08f, 0.82f), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(band);
        _footer = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(6, Height - 13), new Vector2(Width - 12, 12), UiPalette.CreamLo);
        AddChild(_footer);
        BuildInnCard();
        _card = new DoorCard();
        AddChild(_card);
        _card.Position = new Vector2(Width / 2f - 160, 4);
        Visible = false;
    }

    /// <summary>Lays the town out for the region and puts the hero at its gate.</summary>
    public void Enter(CampaignRun run, UnitSprites? sprites, int region)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        _sprites = sprites;
        _art ??= TownArt.Load();
        _region = region;
        _rng = new Random(unchecked((int)(run.World.Seed * 31 + (ulong)region * 7919)));
        LayOut();

        // The cards stay above the signs the layout just added.
        MoveChild(_inn!, GetChildCount() - 1);
        MoveChild(_card!, GetChildCount() - 1);
        _hero = new Vector2(52, (StreetTop + StreetBottom) / 2f + 6);
        _faceLeft = false;
        _walked = 0;
        Active = true;
        Visible = true;
        _inn!.Visible = false;
        _card!.Visible = false;
        _footer!.Text = Loc.T("WASD/방향키 걷기, 클릭한 곳으로 걸어가기 · 문 앞에서 E(또는 문 클릭) 들어가기 · 사람 앞에서 E(또는 사람 우클릭) 말 걸기 · / 무엇을 할까 · Esc 마을 나가기");
        GameAudio.Play("open_001", -10f, 150);
        QueueRedraw();
    }

    public void Leave()
    {
        Active = false;
        _hoverNpc = null;
        Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
        Visible = false;
        _inn!.Visible = false;
        _card!.Visible = false;
        Left?.Invoke();
    }

    /// <summary>Keys while the town is shown; returns true when the key was the town's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!Active || _run is null)
        {
            return false;
        }

        if (_card is { Visible: true } card)
        {
            return card.HandleKey(key);
        }

        if (InnOpen)
        {
            HandleInnKey(key);
            return true;
        }

        switch (key.Keycode)
        {
            case Key.Escape:
                Leave();
                return true;
            case Key.E or Key.Enter or Key.KpEnter:
                Interact();
                return true;
            default:
                return key.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Active || _run is null || InnOpen)
        {
            return;
        }

        if (@event is InputEventMouseMotion)
        {
            // A hand over someone you can talk to or a door you can go in, so the town reads as clickable.
            Vector2 over = GetLocalMousePosition();
            _hoverNpc = NpcAt(over);
            bool live = _hoverNpc is not null || _placed.Any(p => p.Venue is not null && new Rect2(p.Position, p.Piece.Source.Size).HasPoint(over));
            Input.SetDefaultCursorShape(live ? Input.CursorShape.PointingHand : Input.CursorShape.Arrow);
            return;
        }

        if (@event is not InputEventMouseButton { Pressed: true } click || click.ButtonIndex is not (MouseButton.Left or MouseButton.Right))
        {
            return;
        }

        Vector2 at = GetLocalMousePosition();
        if (at.X < 0 || at.Y < 0 || at.X >= Width || at.Y >= Height)
        {
            return;
        }

        if (click.ButtonIndex == MouseButton.Right)
        {
            // Right-click on a person opens what you can do with them at once, without walking over first.
            if (NpcAt(at) is { } near)
            {
                GetViewport().SetInputAsHandled();
                Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
                GameAudio.Play("select_001", -12f, 150);
                PersonMet?.Invoke(near.Id);
            }

            return;
        }

        GetViewport().SetInputAsHandled();
        _pendingDoor = null;
        _pendingNpc = null;
        _stuck = 0;
        foreach (Placed placed in _placed)
        {
            // A click on a building walks to its door and goes in; the gate and the signpost work the same way.
            if (placed.Venue is not null && (placed.Solid.Grow(2).HasPoint(at) || placed.DoorZone.Grow(4).HasPoint(at) || new Rect2(placed.Position, placed.Piece.Source.Size).HasPoint(at)))
            {
                Rect2 zone = placed.DoorZone;
                _walkTo = placed.Venue is "exit" or "wilds" ? zone.GetCenter() : new Vector2(zone.GetCenter().X, zone.End.Y - 3);
                _pendingDoor = placed;
                return;
            }
        }

        if (NpcAt(at) is { } npc)
        {
            _walkTo = npc.Position + new Vector2(npc.Position.X < _hero.X ? 10 : -10, 2);
            _pendingNpc = npc;
            return;
        }

        _walkTo = new Vector2(Mathf.Clamp(at.X, 2, Width - 1), Mathf.Clamp(at.Y, 20, Height - 16));
    }

    /// <summary>The named person under a point of the town, the nearest one when several stand close.</summary>
    private Npc? NpcAt(Vector2 at)
    {
        Npc? best = null;
        float bestDistance = 14f;
        foreach (Npc npc in _npcs)
        {
            // Sprites stand on their feet, so the body sits a little above the position.
            float distance = (npc.Position + new Vector2(0, -6)).DistanceTo(at);
            if (npc.Id >= 0 && !npc.Indoors && distance < bestDistance)
            {
                best = npc;
                bestDistance = distance;
            }
        }

        return best;
    }

    public override void _Process(double delta)
    {
        if (!Active || _run is null)
        {
            return;
        }

        _time += (float)delta;
        if (!InnOpen)
        {
            MoveHero((float)delta);
        }

        MoveNpcs((float)delta);
        UpdatePrompts();
        if (_noticeLeft > 0 && (_noticeLeft -= delta) <= 0 && _innNotice is not null)
        {
            _innNotice.Text = string.Empty;
        }

        if (_inn is { Visible: true })
        {
            RefreshInn();
        }

        float hour = _run.World.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
        Modulate = Colors.White.Lerp(Daylight.MapTint(hour), 0.9f);
        QueueRedraw();
    }

    // ---------------------------------------------------------------- layout

    private void LayOut()
    {
        _placed.Clear();
        _npcs.Clear();
        if (_art is null || _run is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        Region data = world.RegionData(_region);
        int development = world.RealmOf(_region).Development;
        bool seat = world.IsSeat(_region);

        var top = new List<string> { "temple", "school", "house_0", "house_1", "alley" };
        if (seat || development >= 3)
        {
            top.Insert(0, "office");
        }

        var bottom = new List<string> { "tavern", "market", "smithy", "yard" };
        bottom.Add(data.Port ? "harbour" : "house_2");

        // A 군영 wherever soldiers are kept: a seat, a grown town, or any town with the holder's army standing in it.
        int owner = world.Regions[_region].Owner;
        if (seat || development >= 2 || (owner >= 0 && world.MusterAt(_region, owner).Count > 0))
        {
            bottom.Insert(3, "barracks");
        }
        if (development <= 1)
        {
            top.Remove("school");
        }

        Shuffle(top, keepFirst: seat || development >= 3);
        Shuffle(bottom, keepFirst: true);
        Row(top, feetY: StreetTop - 6, facingDown: true);
        Row(bottom, feetY: Height - 18, facingDown: true);

        Place("gate", new Vector2(0, (StreetTop + StreetBottom) / 2f - 20), "exit");
        Place("signpost", new Vector2(Width - 16, StreetTop - 18), "wilds");
        Place("well", new Vector2(Width / 2f - 8, StreetBottom + 2), null);
        for (int i = 0; i < 6; i++)
        {
            Place("tree", new Vector2(8 + i * 80 + _rng.Next(30), _rng.Next(2, 10) - 2), null);
        }

        Place("lantern", new Vector2(Width / 2f - 40, StreetTop - 20), null);
        Place("lantern", new Vector2(Width / 2f + 36, StreetBottom + 2), null);
        Place("crate", new Vector2(Width - 60, StreetBottom + 6), null);
        Place("crate", new Vector2(Width - 52, StreetBottom + 6), null);
        Place("fence", new Vector2(Width - 40, StreetTop - 10), null);
        _placed.Sort((a, b) => a.FeetY.CompareTo(b.FeetY));
        foreach (Label old in _signs)
        {
            old.QueueFree();
        }

        _signs.Clear();
        foreach (Placed placed in _placed)
        {
            if (placed.Venue is null || placed.Venue is "exit" or "wilds")
            {
                continue;
            }

            Label sign = Widgets.Text(LifeText.Venue(placed.Venue), TextStyle.Small, new Vector2(placed.DoorZone.GetCenter().X - 40, placed.Position.Y - 10), new Vector2(80, 12), UiPalette.CreamLo, HorizontalAlignment.Center);
            AddChild(sign);
            _signs.Add(sign);
        }

        int count = 0;
        foreach (Character person in world.People)
        {
            if (count >= 7 || !person.IsAlive || person.Id == _run.HeroId || world.LocationOf(person) != _region || !person.IsAdultAt(world.Day, world.DaysPerYear) || person.Post == CharacterPost.Prisoner)
            {
                continue;
            }

            // Lords and captains walk in their war gear; everyone else in the clothes of the town.
            bool armed = person.Post is CharacterPost.General or CharacterPost.Governor or CharacterPost.Ruler or CharacterPost.Captain;
            int look = armed || _sprites is null ? -1 : _sprites.FolkLookFor(person.Sex == Sex.Female, person.Id);
            var npc = new Npc(person.Id, person.Culture, look) { Position = RandomStreetPoint() };
            npc.Target = npc.Position;
            _npcs.Add(npc);
            count++;
        }

        _groundArt ??= GroundArt.Load();
        _ground = TownGround.Compose(
            new TownGround.Spec(
                Width,
                Height,
                StreetTop,
                StreetBottom,
                data.Terrain.ToString().ToLowerInvariant(),
                data.Port,
                Paved: seat || development >= 4,
                Seed: world.Seed * 31 + (ulong)_region,
                Solids: _placed.Select(p => new Rect2(p.Position, p.Piece.Source.Size)).ToList()),
            _groundArt,
            _art);

        // Townsfolk nobody can talk to, so the street is never empty: more of them in a richer town.
        if (_sprites is { FolkLooks.Count: > 0 } sprites)
        {
            int crowd = 4 + Math.Min(development, 5) + (seat ? 2 : 0);
            for (int i = 0; i < crowd; i++)
            {
                int look = _rng.Next(sprites.FolkLooks.Count);
                var folk = new Npc(-1, data.Culture, look) { Position = RandomStreetPoint(), Wait = (float)_rng.NextDouble() * 3f };
                folk.Target = folk.Position;
                folk.Door = RandomDoor();
                _npcs.Add(folk);
            }
        }
    }

    private void Shuffle(List<string> names, bool keepFirst)
    {
        int start = keepFirst ? 1 : 0;
        for (int i = names.Count - 1; i > start; i--)
        {
            int j = start + _rng.Next(i - start + 1);
            (names[i], names[j]) = (names[j], names[i]);
        }
    }

    private void Row(List<string> names, float feetY, bool facingDown)
    {
        int total = 0;
        foreach (string name in names)
        {
            total += _art!.Get(name).Source.Size.X > 0 ? (int)_art.Get(name).Source.Size.X : 0;
        }

        int gap = Math.Max(6, (Width - 40 - total) / Math.Max(1, names.Count - 1));
        gap = Math.Min(gap, 36);
        int span = total + gap * (names.Count - 1);
        float x = (Width - span) / 2f;
        foreach (string name in names)
        {
            TownPiece piece = _art!.Get(name);
            Place(name, new Vector2(x, feetY - piece.Source.Size.Y), VenueOf(name));
            x += piece.Source.Size.X + gap;
        }
    }

    private static string? VenueOf(string name) => name switch
    {
        "tavern" or "market" or "smithy" or "temple" or "school" or "yard" or "office" or "harbour" or "alley" or "barracks" => name,
        _ => null,
    };

    private void Place(string name, Vector2 at, string? venue)
    {
        if (_art is null || !_art.Has(name))
        {
            return;
        }

        _placed.Add(new Placed(_art.Get(name), new Vector2(Mathf.Round(at.X), Mathf.Round(at.Y)), venue));
    }

    private Vector2 RandomStreetPoint() => new(24 + _rng.Next(Width - 48), StreetTop + 4 + _rng.Next(StreetBottom - StreetTop - 4));

    // ---------------------------------------------------------------- movement

    private void MoveHero(float delta)
    {
        Vector2 move = Vector2.Zero;
        if (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left))
        {
            move.X -= 1;
        }

        if (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right))
        {
            move.X += 1;
        }

        if (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up))
        {
            move.Y -= 1;
        }

        if (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down))
        {
            move.Y += 1;
        }

        bool byKey = move != Vector2.Zero;
        if (byKey)
        {
            _walkTo = null;
            _pendingDoor = null;
            _pendingNpc = null;
        }
        else if (_walkTo is { } goal)
        {
            Vector2 toGoal = goal - _hero;
            if (toGoal.Length() < 2f)
            {
                Arrive();
                _moving = false;
                return;
            }

            move = toGoal;
        }

        _moving = move != Vector2.Zero;
        if (!_moving)
        {
            return;
        }

        Vector2 before = _hero;
        move = move.Normalized() * Mathf.Min(HeroSpeed * delta, move.Length());
        if (move.X != 0)
        {
            _faceLeft = move.X < 0;
        }

        Vector2 next = _hero + new Vector2(move.X, 0);
        if (!Blocked(next))
        {
            _hero = next;
        }

        next = _hero + new Vector2(0, move.Y);
        if (!Blocked(next))
        {
            _hero = next;
        }

        if (_walkTo is not null)
        {
            // A wall in the way: give up on the click after a moment instead of walking on the spot.
            _stuck = _hero.DistanceTo(before) < 0.05f ? _stuck + delta : 0;
            if (_stuck > 0.6f)
            {
                _walkTo = null;
                _pendingDoor = null;
                _pendingNpc = null;
            }
        }

        _walked += move.Length();
        if (_walked > 10f)
        {
            _walked = 0;
            GameAudio.PlayOneOf("footstep0", 4, -22f, 160, 0.1f, first: 0);
        }

        if (_hero.X < 2)
        {
            Leave();
        }

        _hero.X = Mathf.Clamp(_hero.X, 0, Width - 1);
        _hero.Y = Mathf.Clamp(_hero.Y, 20, Height - 16);
    }

    private bool Blocked(Vector2 feet)
    {
        var body = new Rect2(feet.X - 3, feet.Y - 3, 6, 3);
        foreach (Placed placed in _placed)
        {
            if (placed.Solid.Intersects(body))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The doorstep of a house or venue, where townsfolk go in for the night and come out at dawn.</summary>
    private Vector2? RandomDoor()
    {
        List<Placed> homes = _placed.Where(p => p.Venue is not ("exit" or "wilds") && (p.Venue is not null || p.Piece.Name.StartsWith("house", StringComparison.Ordinal))).ToList();
        if (homes.Count == 0)
        {
            return null;
        }

        Rect2 zone = homes[_rng.Next(homes.Count)].DoorZone;
        return new Vector2(zone.GetCenter().X, zone.End.Y - 2);
    }

    private void MoveNpcs(float delta)
    {
        float hour = _run!.World.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
        bool night = Daylight.IsNight(hour);
        foreach (Npc npc in _npcs)
        {
            // Townsfolk go home at dusk and come back out at dawn; the people with names keep their own hours.
            if (npc.Id < 0 && npc.Door is { } door)
            {
                if (night && !npc.Indoors)
                {
                    npc.Target = door;
                    npc.Wait = 0;
                    if (npc.Position.DistanceTo(door) < 2f)
                    {
                        npc.Indoors = true;
                        continue;
                    }
                }
                else if (night && npc.Indoors)
                {
                    continue;
                }
                else if (!night && npc.Indoors)
                {
                    npc.Indoors = false;
                    npc.Position = door;
                    npc.Target = RandomStreetPoint();
                    npc.Wait = (float)_rng.NextDouble() * 2f;
                }
            }

            if (npc.Wait > 0)
            {
                npc.Wait -= delta;
                continue;
            }

            Vector2 to = npc.Target - npc.Position;
            bool homeward = night && npc.Id < 0 && npc.Door is not null;
            if (to.Length() < 1.5f)
            {
                npc.Target = RandomStreetPoint();
                npc.Wait = 1.5f + (float)_rng.NextDouble() * 4f;
                continue;
            }

            Vector2 step = to.Normalized() * NpcSpeed * delta;
            Vector2 next = npc.Position + step;
            if (Blocked(next) && !homeward)
            {
                npc.Target = RandomStreetPoint();
                continue;
            }

            npc.FaceLeft = step.X < 0;
            npc.Position = next;
            npc.Walked += step.Length();
        }
    }

    private void UpdatePrompts()
    {
        _atDoor = null;
        _nearNpc = null;
        foreach (Placed placed in _placed)
        {
            if (placed.Venue is not null && placed.DoorZone.HasPoint(_hero))
            {
                _atDoor = placed;
                break;
            }
        }

        if (_atDoor is null)
        {
            float best = 14f;
            foreach (Npc npc in _npcs)
            {
                if (npc.Id < 0)
                {
                    continue;
                }

                float d = npc.Position.DistanceTo(_hero);
                if (d < best)
                {
                    best = d;
                    _nearNpc = npc;
                }
            }
        }

        string? text = _atDoor is { } door
            ? door.Venue switch
            {
                "exit" => Loc.T("E 마을을 떠난다"),
                "wilds" => Loc.T("E 들판으로 (사냥·채집·길)"),
                "tavern" => Loc.T("E 주막 (끼니·방·일·노름)"),
                "office" => Loc.T("E 관아 (출사·내정·일거리)"),
                "barracks" => Loc.T("E 군영 (작전·출전·모병)"),
                _ => Loc.F("E {0}", LifeText.Venue(door.Venue!)),
            }
            : _nearNpc is { } near && _run!.World.CharacterById(near.Id) is { } person ? Loc.F("E {0}에게 말을 건다", person.Shown()) : null;
        _prompt!.Visible = text is not null && !InnOpen;
        if (text is not null)
        {
            _prompt.Text = text;
            Vector2 anchor = _atDoor is { } d2 ? new Vector2(d2.DoorZone.GetCenter().X, d2.DoorZone.Position.Y - 4) : _hero;
            _prompt.Position = new Vector2(Mathf.Clamp(anchor.X - 80, 0, Width - 160), Mathf.Clamp(anchor.Y - SpriteSize - 12, 0, Height - 12));
        }

        _nameTag!.Visible = false;
        if (_nearNpc is { } tagged && _run!.World.CharacterById(tagged.Id) is { } who)
        {
            _nameTag.Visible = !InnOpen;
            _nameTag.Text = who.Shown();
            _nameTag.Position = new Vector2(Mathf.Clamp(tagged.Position.X - 60, 0, Width - 120), tagged.Position.Y - SpriteSize - 2);
        }
    }

    /// <summary>The click's goal is reached: go through the door or greet the person that was clicked.</summary>
    private void Arrive()
    {
        Placed? door = _pendingDoor;
        Npc? npc = _pendingNpc;
        _walkTo = null;
        _pendingDoor = null;
        _pendingNpc = null;
        UpdatePrompts();
        if ((door is not null && _atDoor == door) || (npc is not null && _nearNpc == npc))
        {
            Interact();
        }
    }

    private void Interact()
    {
        if (_atDoor is { } door)
        {
            switch (door.Venue)
            {
                case "exit":
                    Leave();
                    break;
                case "tavern":
                    OpenInn();
                    break;
                default:
                    GameAudio.Play("creak1", -12f, 150);
                    VenueEntered?.Invoke(door.Venue!);
                    break;
            }
        }
        else if (_nearNpc is { } npc)
        {
            GameAudio.Play("select_001", -12f, 150);
            PersonMet?.Invoke(npc.Id);
        }
    }

    // ---------------------------------------------------------------- the inn card

    private void BuildInnCard()
    {
        _inn = Widgets.Panel("panel_title", new Vector2(Width / 2f - 120, 30), new Vector2(240, 150));
        _inn.Visible = false;
        _innTitle = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(12, 6), new Vector2(216, 14), UiPalette.GoldHi);
        _inn.AddChild(_innTitle);
        _inn.AddChild(Widgets.Panel("well", new Vector2(8, 26), new Vector2(224, 96)));
        _innBody = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(14, 30), new Vector2(212, 90), UiPalette.Cream);
        _innBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _inn.AddChild(_innBody);
        _innNotice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 126), new Vector2(216, 12), UiPalette.Jade);
        _inn.AddChild(_innNotice);
        _inn.AddChild(Widgets.Text(Loc.T("Enter 주막 안으로 · Esc 닫기"), TextStyle.Muted, new Vector2(12, 137), new Vector2(216, 12)));
        AddChild(_inn);
    }

    private void OpenInn()
    {
        _inn!.Visible = true;
        RefreshInn();
        GameAudio.Play("bookOpen", -8f, 100);
        UiFx.PopIn(_inn);
    }

    private void RefreshInn()
    {
        if (_run?.Hero is not { } hero)
        {
            return;
        }

        CampaignWorld world = _run.World;
        DailyRecord? daily = world.DailyOf(hero.Id);
        int hunger = daily?.Hunger ?? 0;
        int fatigue = daily?.Fatigue ?? 0;
        int price = world.InnPrice(_region);
        bool lodged = daily is { } d && d.LodgedRegion == _region && d.LodgedUntilDay >= world.Day;
        _innTitle!.Text = Loc.F("{0} 주막 · 은 {1}", _run.RegionName(_region), hero.Silver);
        string room = world.HomeOf(hero) == _region ? Loc.T("여기가 집이다 · 잠자리는 공짜") : lodged ? Loc.F("방을 잡아 두었다 ({0}일까지)", daily!.LodgedUntilDay + 1) : Loc.F("하룻밤 은 {0}", price);
        _innBody!.Text = Loc.F("허기 {0} · 피로 {1} · {2}시\n\n1  끼니를 든다 (은 {3}) — 허기가 가시고 시름이 조금 준다\n2  하룻밤 묵는다 (은 {4}) — 밤 {5}시에 알아서 눕는다\n3  지금 눕는다 — 여덟 시간, 방이 없으면 한데서 잔다\n\n{6}",
            hunger, fatigue, world.HourOfDay, CampaignWorld.DinnerPrice, price, CampaignWorld.BedHour, room);
    }

    private void HandleInnKey(InputEventKey key)
    {
        if (_run?.Hero is not { } hero)
        {
            _inn!.Visible = false;
            return;
        }

        CampaignWorld world = _run.World;
        switch (key.Keycode)
        {
            case Key.Escape:
                _inn!.Visible = false;
                GameAudio.Play("bookClose", -10f, 100);
                break;
            case Key.Enter or Key.KpEnter:
                _inn!.Visible = false;
                VenueEntered?.Invoke("tavern");
                break;
            case Key.Key1 or Key.Kp1:
                if (world.DineObstacle(hero) is { } why1)
                {
                    Notice(LifeText.Obstacle(why1 == "silver" ? "silver" : why1));
                }
                else
                {
                    _run.Dine();
                    GameAudio.Play("handleCoins1", -12f, 100);
                    Notice(Loc.T("국밥 한 그릇에 몸이 풀린다"));
                }

                break;
            case Key.Key2 or Key.Kp2:
                if (world.LodgeObstacle(hero, 1) is { } why2)
                {
                    Notice(LifeText.Obstacle(why2));
                }
                else
                {
                    _run.Lodge(1);
                    GameAudio.Play("handleCoins2", -12f, 100);
                    Notice(Loc.T("윗방을 잡았다"));
                }

                break;
            case Key.Key3 or Key.Kp3:
                if (world.DailyObstacle(hero) is { } why3)
                {
                    Notice(LifeText.Obstacle(why3));
                }
                else
                {
                    _run.Sleep(CampaignWorld.NightHours);
                    _inn!.Visible = false;
                    GameAudio.Play("cloth1", -12f, 100);
                }

                break;
            default:
                break;
        }
    }

    private void Notice(string text)
    {
        _innNotice!.Text = text;
        _noticeLeft = 3;
    }

    // ---------------------------------------------------------------- drawing

    public override void _Draw()
    {
        if (!Active || _run is null || _art is null)
        {
            return;
        }

        DrawGround();
        var order = new List<(float Y, Action Draw)>();
        foreach (Placed placed in _placed)
        {
            Placed p = placed;
            order.Add((p.FeetY, () => DrawPiece(p)));
        }

        foreach (Npc npc in _npcs)
        {
            if (npc.Indoors)
            {
                continue;
            }

            Npc n = npc;
            order.Add((n.Position.Y, () =>
            {
                if (n == _hoverNpc)
                {
                    DrawArc(n.Position - new Vector2(0, 1), 8f, 0, Mathf.Tau, 16, new Color(UiPalette.Cream, 0.85f), 1f);
                }

                DrawPerson(n.Culture, n.Position, n.FaceLeft, n.Walked, n.Wait <= 0, look: n.Look);
            }));
        }

        Character? hero = _run.Hero;
        if (hero is not null)
        {
            order.Add((_hero.Y + 0.1f, () => DrawPerson(hero.Culture, _hero, _faceLeft, _walked + _time * (_moving ? 40f : 0f), _moving, ring: true)));
        }

        if (_walkTo is { } marker && !InnOpen)
        {
            float pulse = 3f + Mathf.Sin(_time * 6f) * 1.5f;
            DrawArc(marker, pulse, 0, Mathf.Tau, 12, new Color(UiPalette.GoldHi, 0.8f), 1f);
        }

        if (hero is not null && _run.World.IsAsleep(hero))
        {
            float bob = Mathf.Sin(_time * 2f) * 2f;
            DrawString(PixelFont.Small, new Vector2(_hero.X + 8, _hero.Y - SpriteSize - 2 + bob), "Zz", HorizontalAlignment.Left, -1, PixelFont.SmallSize, UiPalette.Sky);
        }

        order.Sort((a, b) => a.Y.CompareTo(b.Y));
        foreach ((float _, Action draw) in order)
        {
            draw();
        }

        float hour = _run.World.Tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
        if (Daylight.IsNight(hour))
        {
            foreach (Placed placed in _placed)
            {
                if (placed.Piece.Name is "lantern" or "tavern" or "alley" or "harbour")
                {
                    Vector2 at = placed.Piece.Name == "lantern" ? placed.Position + new Vector2(4, 4) : placed.DoorZone.GetCenter() - new Vector2(0, 14);
                    float pulse = 1f + 0.08f * Mathf.Sin(_time * 3f + at.X);
                    DrawCircle(at, 14f * pulse, Glow);
                    DrawCircle(at, 6f * pulse, new Color(1f, 0.85f, 0.5f, 0.45f));
                }
            }
        }

        DrawRect(new Rect2(0, 0, Width, Height), new Color(0, 0, 0, 0), false);
    }

    private void DrawGround()
    {
        if (_ground is not null)
        {
            DrawTexture(_ground, Vector2.Zero);
            return;
        }

        Rect2 grass = _art!.Get("ground_grass").Source;
        Rect2 path = _art.Get("ground_path").Source;
        Rect2 dirt = _art.Get("ground_dirt").Source;
        bool coast = _run!.World.RegionData(_region).Port;
        Rect2 water = _art.Get("ground_water").Source;
        Rect2 sand = _art.Get("ground_sand").Source;
        for (int y = 0; y < Height; y += Tile)
        {
            for (int x = 0; x < Width; x += Tile)
            {
                Rect2 source = y >= StreetTop && y < StreetBottom ? path : grass;
                if (coast && y >= Height - Tile * 2)
                {
                    source = y >= Height - Tile ? water : sand;
                }
                else if (((x / Tile) * 7 + (y / Tile) * 13) % 11 == 0 && source.Position == grass.Position)
                {
                    source = dirt;
                }

                DrawTextureRectRegion(_art.Sheet, new Rect2(x, y, Tile, Tile), source);
            }
        }

        // The lane from the gate and the lane out to the fields.
        DrawRect(new Rect2(0, StreetTop + 8, 40, 16), new Color("#c4aa76"));
    }

    private void DrawPiece(Placed placed)
    {
        Rect2 source = placed.Piece.Source;
        DrawRect(new Rect2(placed.Position.X + 2, placed.FeetY - 2, source.Size.X - 4, 3), Shadow);
        DrawTextureRectRegion(_art!.Sheet, new Rect2(placed.Position, source.Size), source);
        if (placed.Venue is not null && placed.Venue is not "exit")
        {
            Rect2 zone = placed.DoorZone;
            Color mark = placed == _atDoor ? new Color(1f, 0.85f, 0.4f, 0.55f) : new Color(1f, 1f, 1f, 0.12f);
            DrawRect(new Rect2(zone.Position.X + 2, zone.Position.Y + 1, zone.Size.X - 4, 2), mark);
        }
    }

    private void DrawPerson(ContentId culture, Vector2 feet, bool faceLeft, float walked, bool moving, bool ring = false, int look = -1)
    {
        ImageTexture? folkSheet = look >= 0 ? _sprites?.ForFolk(culture) : null;
        ImageTexture? sheet = folkSheet ?? _sprites?.ForGeneral(culture);
        DrawRect(new Rect2(feet.X - 5, feet.Y - 2, 10, 3), Shadow);
        if (ring)
        {
            DrawArc(feet - new Vector2(0, 1), 7f, 0, Mathf.Tau, 16, new Color("#f2c23a"), 1f);
        }

        if (sheet is null || _sprites is null)
        {
            DrawRect(new Rect2(feet.X - 4, feet.Y - 16, 8, 16), UiPalette.Cream);
            return;
        }

        int frame = moving ? 1 + (int)(walked / 6f) % 4 : 0;
        Rect2 src = folkSheet is not null ? _sprites.FolkRect(look, frame) : _sprites.FrameRect(frame);
        var dest = new Rect2(feet.X - SpriteSize / 2f, feet.Y - SpriteSize + 3, SpriteSize, SpriteSize);
        if (faceLeft)
        {
            src = new Rect2(src.Position.X + src.Size.X, src.Position.Y, -src.Size.X, src.Size.Y);
        }

        DrawTextureRectRegion(sheet, dest, src);
    }

    /// <summary>A piece of the sheet put down in the town; the bottom of its picture is where its feet stand.</summary>
    private sealed class Placed
    {
        public Placed(TownPiece piece, Vector2 position, string? venue)
        {
            Piece = piece;
            Position = position;
            Venue = venue;
            Vector2 size = piece.Source.Size;
            FeetY = position.Y + piece.Feet;
            float solidTop = position.Y + size.Y * 0.45f;
            Solid = venue == "exit" ? new Rect2(position.X, solidTop, size.X - 30, 1) : new Rect2(position.X + 1, solidTop, size.X - 2, FeetY - solidTop);
            float doorX = piece.Door >= 0 ? position.X + piece.Door : position.X + size.X / 2f;
            DoorZone = venue == "exit"
                ? new Rect2(position.X + 10, position.Y + 8, size.X - 10, size.Y - 8)
                : venue == "wilds"
                    ? new Rect2(position.X - 14, position.Y - 6, size.X + 20, size.Y + 16)
                    : new Rect2(doorX - 9, FeetY - 1, 18, 9);
        }

        public TownPiece Piece { get; }

        public Vector2 Position { get; }

        public string? Venue { get; }

        public float FeetY { get; }

        public Rect2 Solid { get; }

        public Rect2 DoorZone { get; }
    }

    private sealed class Npc
    {
        public Npc(int id, ContentId culture, int look)
        {
            Id = id;
            Culture = culture;
            Look = look;
        }

        /// <summary>The person's id, or -1 for a townsperson nobody can talk to.</summary>
        public int Id { get; }

        /// <summary>Row in the culture's folk sheet, or -1 to walk in the general's sheet.</summary>
        public int Look { get; }

        public ContentId Culture { get; }

        public Vector2 Position { get; set; }

        public Vector2 Target { get; set; }

        public float Wait { get; set; }

        public bool FaceLeft { get; set; }

        public float Walked { get; set; }

        /// <summary>The doorstep a townsperson goes in at for the night, if the town gave them one.</summary>
        public Vector2? Door { get; set; }

        /// <summary>Inside for the night: neither drawn nor walking until dawn.</summary>
        public bool Indoors { get; set; }
    }
}

/// <summary>One picture of the town sheet: where it is, where its feet are and where its door is.</summary>
public readonly record struct TownPiece(string Name, Rect2 Source, int Feet, int Door);

/// <summary>The town sheet painted by tools/townpaint/paint.py and its atlas.</summary>
public sealed class TownArt
{
    private const string Root = "res://assets/town/";
    private readonly Dictionary<string, TownPiece> _pieces;

    private TownArt(ImageTexture sheet, Dictionary<string, TownPiece> pieces)
    {
        Sheet = sheet;
        _pieces = pieces;
    }

    public ImageTexture Sheet { get; }

    public bool Has(string name) => _pieces.ContainsKey(name);

    public TownPiece Get(string name) => _pieces.TryGetValue(name, out TownPiece piece) ? piece : new TownPiece(name, new Rect2(0, 0, 0, 0), 0, -1);

    public static TownArt? Load()
    {
        string json = Godot.FileAccess.GetFileAsString(Root + "town.json");
        string png = Root + "town.png";
        if (string.IsNullOrEmpty(json) || !Godot.FileAccess.FileExists(png))
        {
            GD.PushError("Town art is missing: run tools/townpaint/paint.py.");
            return null;
        }

        Manifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<Manifest>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException error)
        {
            GD.PushError($"Bad town manifest: {error.Message}");
            return null;
        }

        var image = new Image();
        if (manifest is null || image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(png)) != Error.Ok)
        {
            return null;
        }

        var pieces = new Dictionary<string, TownPiece>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, PieceInfo> pair in manifest.Pieces)
        {
            PieceInfo p = pair.Value;
            pieces[pair.Key] = new TownPiece(pair.Key, new Rect2(p.X, p.Y, p.W, p.H), p.Feet, p.Door ?? -1);
        }

        return new TownArt(ImageTexture.CreateFromImage(image), pieces);
    }

    private sealed class Manifest
    {
        [JsonPropertyName("pieces")]
        public Dictionary<string, PieceInfo> Pieces { get; set; } = new();
    }

    private sealed class PieceInfo
    {
        public int X { get; set; }

        public int Y { get; set; }

        public int W { get; set; }

        public int H { get; set; }

        public int Feet { get; set; }

        public int? Door { get; set; }
    }
}
