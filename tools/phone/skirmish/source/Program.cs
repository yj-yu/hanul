using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Core;
using Hanul.Sim.Content;
using Hanul.Sim.Numerics;
using System.IO.Compression;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
[assembly: SupportedOSPlatform("browser")]

internal static partial class Program
{
    public static void Main() {}
    private static readonly string[] Nations = ["hanmoe","cheonwon","amanagi","barga_clans","garam_thrones","byeotnuri","eldmark","jargai","karamsar","mahadipa"];
    private static ContentDatabase? _data, _classic;
    private static Simulation<BattleWorld> _game = null!;
    private static BattleAi _opponent = null!;
    private static int _sequence;
    private static BattleWorld World => _game.World;
    private static ContentDatabase Catalogue(string archive = "skirmish.zip")
    {
        return LoadCatalogue(typeof(Program).Assembly.GetManifestResourceStream(archive)!);
    }

    private static ContentDatabase LoadCatalogue(Stream source)
    {
        using var zip = new ZipArchive(source);
        var files = new List<ContentFile>();
        foreach (var p in zip.Entries)
        {
            var b = new byte[p.Length];
            using var s = p.Open();
            s.ReadExactly(b);
            files.Add(new ContentFile(p.FullName,b));
        }
        return ContentDatabase.Load(files);
    }

    private static FixVec2 _aim;
    private static int _aimUntil;

    [JSExport]
    public static string Start(int faction, int rival, int seed, int terrain, int weather)
    {
        // Keep the original content fingerprint and unit order for existing six-culture
        // matches. Even an unrelated addition to the catalogue invalidates a field save.
        ContentDatabase data = faction < 6 && rival < 6
            ? _classic ??= Catalogue("classic.zip") : _data ??= Catalogue();
        static ContentId Id(int index) => ContentId.Parse("core:culture/"+Nations[index]);
        BattleSetup setup = BattleSetup.Skirmish(data,(ulong)seed,Id(faction),Id(rival),
            terrain:(Terrain)terrain, weather:(BattleWeather)weather, wonders:true);
        return Deploy(setup);
    }

    private static string Deploy(BattleSetup setup)
    {
        _game = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        _opponent = new BattleAi(1, 1, setup.Seed ^ 0xB2);
        _sequence = _aimUntil = 0;
        _aim = FixVec2.Zero;
        return string.Join(',', World.Squads.Select(s=>World.UnitTypeOf(s).Id.Name));
    }

    [JSExport]
    public static byte[] Field() => World.Field.Cells.ToArray();

    // Match phone aiming in BattleScene.Phone. A dash always follows the stick.
    private static FixVec2 Aim(General hero, FixVec2 move, GeneralButtons buttons)
    {
        if ((buttons & GeneralButtons.Dash) != 0 && move != FixVec2.Zero) return move;
        if (World.Tick >= _aimUntil)
        {
            _aimUntil = World.Tick + Math.Max(1,SimClock.BattleTicksPerSecond/6);
            _aim = FixVec2.Zero;
            Fix64 best = Fix64.MaxValue;
            void Consider(FixVec2 point)
            {
                var offset = point-hero.Position;
                if (offset == FixVec2.Zero || offset.LengthSquared >= best) return;
                best = offset.LengthSquared;
                _aim = offset;
            }
            foreach (var g in World.Generals)
                if (g.IsAlive && g.Side!=0) Consider(g.Position);
            foreach (var s in World.Squads)
                if (s.Side!=0 && s.IsFighting && !s.Hidden) Consider(s.Anchor);
            if (best < Fix64.FromInt(196))
            {
                best = Fix64.MaxValue;
                foreach (var g in World.Generals)
                    if (g.IsAlive && g.Side!=0) Consider(g.Position);
                foreach (ref readonly var s in World.Soldiers)
                    if (s.Side!=0 && s.State==SoldierState.Fighting && !World.Squads[s.SquadId].Hidden)
                        Consider(s.Position);
            }
        }
        return _aim != FixVec2.Zero ? _aim : move != FixVec2.Zero ? move : FixVec2.FromAngle(hero.Facing);
    }

    [JSExport]
    public static void Step(int x, int y, int actions)
    {
        if (World.IsOver) return;
        var move = new FixVec2(Fix64.FromFraction(x,100), Fix64.FromFraction(y,100)).ClampLength(Fix64.One);
        var buttons = (GeneralButtons)actions;
        _game.Submit(new GeneralInputCommand {
            GeneralId=0, Tick=World.Tick, PlayerId=0, Sequence=_sequence++, Move=move,
            Aim=Aim(World.Generals[0],move,buttons), Buttons=buttons
        });
        foreach (var c in _opponent.Think(World)) _game.Submit(c);
        _game.Advance();
    }

    [JSExport]
    public static int Order(int mask,int action,double x,double y)
    {
        if (World.IsOver) return 0;
        var selected = World.Squads.Where(s=>s.Side==0 && (mask & 1<<s.Id)!=0 && s.IsFighting).ToList();
        if (action==4 && !World.Generals[0].IsAlive) return 0;
        if (action==5) selected.RemoveAll(s=>!World.UnitTypeOf(s).Stats.IsRanged);
        bool light = selected.Any(s=>!s.FireArrows);
        var target = new FixVec2(Fix64.FromDouble(Math.Clamp(x,1,199)),Fix64.FromDouble(Math.Clamp(y,1,199)));
        int sent = 0;
        foreach (var s in selected)
        {
            if (action==5)
            {
                _game.Submit(new SquadFireCommand { Tick=World.Tick, PlayerId=0, Sequence=_sequence++,
                    SquadId=s.Id, Fire=light });
            }
            else if (action>=10 && action<=15)
            {
                _game.Submit(new SquadFormationCommand { Tick=World.Tick, PlayerId=0, Sequence=_sequence++,
                    SquadId=s.Id, Formation=(FormationKind)(action-10) });
            }
            else if (action>=0 && action<=4)
            {
                var goal=FixVec2.Zero;
                if (action==1)
                {
                    // Keep marching units apart around the destination.
                    double row = sent-(selected.Count-1)*.5;
                    goal = target+new FixVec2(Fix64.Zero,Fix64.FromDouble(Math.Clamp(row*9,1-y,199-y)));
                }
                if (action==4) goal=(s.Anchor-World.Generals[0].Position).ClampLength(Fix64.FromInt(24));
                _game.Submit(new SquadOrderCommand { Tick=World.Tick, PlayerId=0, Sequence=_sequence++,
                    SquadId=s.Id, Order=(SquadOrderKind)action, TargetPosition=goal });
            }
            else return 0;
            sent++;
        }
        return action==5 && !light ? -sent : sent;
    }

    // One snapshot per simulation tick. The worker transfers the compact view
    // to the renderer. The simulation remains the only writer of game state.
    private static double[] _frame = [];
    [JSExport]
    public static double[] Frame()
    {
        var w = World;
        var shots = w.Projectiles;
        int count = 8 + w.Generals.Count*18 + w.Squads.Count*19 + w.Soldiers.Length*8
            + shots.Length*8 + w.Fires.Burning.Count;
        if (_frame.Length!=count) _frame = new double[count];
        var f = _frame;
        int i=0;
        void Point(FixVec2 p) { f[i++]=p.X.ToDouble(); f[i++]=p.Y.ToDouble(); }
        f[i++]=w.Tick; f[i++]=w.Winner; f[i++]=w.AliveCount(0); f[i++]=w.AliveCount(1);
        f[i++]=w.Squads.Count; f[i++]=w.Soldiers.Length; f[i++]=shots.Length; f[i++]=w.Fires.Burning.Count;
        foreach (var g in w.Generals)
        {
            Point(g.Position); f[i++]=g.Facing.ToDouble(); f[i++]=g.Hp; f[i++]=g.Stats.Hp;
            f[i++]=g.Stamina.ToDouble(); f[i++]=g.Stats.MaxStamina;
            f[i++]=g.AttackCooldown; f[i++]=g.DashTicks; f[i++]=g.DashCooldown; f[i++]=g.RallyCooldown;
            f[i++]=g.SkillCooldowns[0]; f[i++]=g.SkillCooldowns[1]; f[i++]=g.Kills;
            f[i++]=g.SkillCasts; f[i++]=g.RallyShouts; f[i++]=g.IsAlive ? 1 : 0; f[i++]=g.Blocking ? 1 : 0;
        }
        foreach (var q in w.Squads)
        {
            Point(q.Anchor); f[i++]=q.Facing.ToDouble(); f[i++]=q.Side;
            f[i++]=q.Alive; f[i++]=q.SoldierCount; f[i++]=q.Morale.ToDouble();
            f[i++]=(int)q.State; f[i++]=(int)q.Order; f[i++]=q.Hidden && q.Side!=0 ? 1 : 0;
            f[i++]=q.FirstSoldier; f[i++]=(int)q.Formation; f[i++]=q.FireArrows ? 1 : 0;
            f[i++]=q.SpellCooldown; Point(q.TargetPosition); f[i++]=q.WardTicks; f[i++]=q.BlindTicks;

            // Tactical controls use the same eligibility checks as Order and RallyShout.
            // Nothing about a hidden enemy should reach the player's tactical overlay.
            int flags = 0;
            if (q.Side == 0)
            {
                if (w.UnitTypeOf(q).Stats.IsRanged) flags |= 1;
                if (BattleWorld.CanRally(q)) flags |= 2;
                if (w.Generals[0].IsAlive && w.IsRallyShoutSquadTarget(w.Generals[0], q)
                    && w.RallyShoutChangesFormation(q)) flags |= 4;
            }
            f[i++]=flags;
        }
        foreach (ref readonly var a in w.Soldiers)
        {
            Point(a.Position); f[i++]=(int)a.State; f[i++]=a.SquadId; f[i++]=a.Hp; f[i++]=a.Cooldown;
            f[i++]=a.MovingTicks; f[i++]=a.TargetId;
        }
        foreach (var p in shots)
        {
            Point(p.Origin); Point(p.Target);
            f[i++]=p.TotalTicks; f[i++]=p.TicksLeft; f[i++]=p.Side; f[i++]=p.Flaming ? 1 : 0;
        }
        foreach (int cell in w.Fires.Burning) f[i++]=cell;
        return f;
    }

    [JSExport]
    public static string State() => $"{World.Tick} {World.AliveCount(0)} {World.AliveCount(1)} {World.Generals[0].Hp} {World.Winner} {_game.LastHash:x16}";
}
