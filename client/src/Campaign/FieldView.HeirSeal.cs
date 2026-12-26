using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    internal Action<int>? OpenHeirLetter { get; set; }

    private sealed class SealScene(int hero, int region, int entry, Vector2 desk, Vector2 pot, float start, HeirRiceOffer? rice)
    {
        public readonly int Hero = hero, Region = region, Entry = entry;
        public readonly Vector2 Desk = desk, Pot = pot;
        public readonly HeirRiceOffer? Rice = rice;
        public HeirSealOffer? Route;
        public float Start = start;
        public bool? Bought;
        public int Tick = -1;
        public Rect2 First, Second;
    }

    private SealScene? _sealScene;
    private HeirRiceOffer? _sealSale;
    private int _sealTick = -1, _sealEntry = -1;
    private Rect2 _sealHint;
    private float _sawPrint = -1;

    private void EndSeal()
    {
        _sawPrint = -1;
        _sealScene = null;
        _sealSale = null;
        _sealTick = _sealEntry = -1;
        _sealHint = default;
    }

    private bool AtPotWithLetter => _sealEntry >= 0 && PotVisible && _potSinging >= 0;
    private bool AtSealTable(SealScene g) => _walkTo == null && _hero.DistanceTo(g.Desk) <= 12;

    private void TendSeal()
    {
        if (_run is not { } run || _sea || !_hasTown || Peek || InteractionOpen || _way >= 0
            || _vein != null || _grain != null || _teaBirds.Count > 0)
        {
            EndSeal();
            return;
        }
        if (_sealScene is not { } g)
        {
            if (run.World.SealCarriedBy(run.HeroId) is { Served: true } seal
                && seal.Offer.Destination == _region && _hero.DistanceTo(_gate) <= 42)
            {
                if (_sawPrint < 0 && AcceptsWorldInput) _sawPrint = _time;
            }
            else _sawPrint = -1;
            if (_sealTick == run.World.Tick) return;
            _sealTick = run.World.Tick;
            _sealEntry = run.World.HeirLetterAt(run.HeroId, _region);
            _sealSale = run.World.HeirRiceFor(run.HeroId) is { } sale && sale.Seal.Offer.Destination == _region
                && run.SealReady(sale.Seal.Offer.Army) ? sale : null;
            return;
        }
        if (g.Hero != run.HeroId || g.Region != _region || (_walkTo == null && _hero.DistanceTo(g.Desk) > 104))
        {
            EndSeal();
            return;
        }
        if (g.Tick == run.World.Tick) return;
        g.Tick = run.World.Tick;
        g.First = g.Second = default;
        if (g.Rice == null)
            g.Route = run.World.HeirSealFor(g.Hero);
        else if (g.Bought == null && run.World.HeirRiceFor(g.Hero) != g.Rice)
        {
            EndSeal();
            Toast(Loc.T("곳간 사정이 바뀌었다. 다시 물어보자."));
        }
    }

    private void ApproachSealTable()
    {
        if (_run is not { } run || (!AtPotWithLetter && _sealSale == null)) return;
        if (GrainPlaces(_sealSale == null) is not { } stops || !WalkToFieldPoint(stops.Guard))
        {
            Toast(Loc.T("이곳에서는 거기까지 걸어갈 길이 없다."));
            return;
        }
        _sealScene = new(run.HeroId, _region, _sealEntry, stops.Guard, stops.Fire, _time, _sealSale);
        LeaveRicePot();
        ResetMoonTrail();
        run.Time.Pause();
        _sealHint = _grainInvite = default;
    }

    private void AnswerSeal(SealScene g, bool note)
    {
        if (_run is not { } run || !AtSealTable(g) || g.Bought != null ||
            (note ? g.Second : g.First).Size.X <= 0 || g.Tick != run.World.Tick) return;
        g.First = g.Second = default;
        if (g.Rice is { } sale)
        {
            note |= sale.Bags == 0;
            if (run.GivePrint(sale, note))
            {
                g.Start = _time;
                g.Bought = !note;
                GameAudio.Play(note ? "open_001" : "handleCoins1", -8f, 100);
                return;
            }
        }
        else if (run.World.SagaWaits(g.Entry))
        {
            OpenHeirLetter?.Invoke(g.Entry);
            return;
        }
        else if (g.Route is { } route && run.CarryPrint(route))
        {
            Leave();
            run.Note(Loc.F("손도장을 품었다. {0}에 도착하면 V로 성문에 가자.", run.RegionName(route.Destination)));
            return;
        }
        EndSeal();
        Toast(Loc.T("곳간 사정이 바뀌었다. 다시 물어보자."));
    }

    private bool SealKey(InputEventKey key)
    {
        if (!AcceptsWorldInput || _way >= 0 || InteractionOpen || key.MetaPressed || key.AltPressed || key.ShiftPressed)
            return false;
        if (_sealScene is not { } g)
        {
            if (key.Keycode != Key.E || !(key.CtrlPressed ? _sealSale != null : AtPotWithLetter)) return false;
            if (!key.Echo) ApproachSealTable();
            return true;
        }
        if (key.Keycode == Key.Escape)
        {
            CancelFieldWalk();
            EndSeal();
        }
        else if (key.Keycode is Key.E or Key.Key2)
        {
            if (!key.CtrlPressed && !key.Echo) AnswerSeal(g, key.Keycode == Key.Key2);
        }
        else return false;
        return true;
    }

    private bool SealClick(Vector2 point)
    {
        if (!AcceptsWorldInput || InteractionOpen || _way >= 0) return false;
        if (_sealScene is not { } g)
        {
            if (!_sealHint.HasPoint(point)) return false;
            ApproachSealTable();
        }
        else if (g.First.HasPoint(point)) AnswerSeal(g, false);
        else if (g.Second.HasPoint(point)) AnswerSeal(g, true);
        else return false;
        return true;
    }

    private void DrawSeal(Vector2 offset)
    {
        _sealHint = default;
        if (_run is not { } run || InteractionOpen || _postcardFrame || _way >= 0) return;
        Rect2 Say(int y, string text) => BirdCaption(new Vector2(Width / 2, y), text);
        if (_sealScene is not { } g)
        {
            if (_sealSale is { } offer)
                _sealHint = Say(Height - 38, "Ctrl+E  " + Loc.F("{0}에게 {1}의 손도장 전하기",
                    run.PersonName(offer.Seal.Offer.To), run.PersonName(offer.Seal.Offer.Child)));
            else if (AtPotWithLetter)
                _sealHint = Say(Height - 38, Loc.T("E  성벽 위 보초에게 따뜻한 밥 한 그릇 가져가기"));
            else if (run.World.SealCarriedBy(run.HeroId) is { Served: true } seal
                && seal.Offer.Destination == _region && _grain == null && _vein == null && _teaBirds.Count == 0)
            {
                Vector2 hook = FieldPoint(_gate, offset) + new Vector2(-33, -13) * GrainScale;
                DrawFamilyPrint(hook, GrainScale * 0.84f, seal.Bags, _time + 1);
                if (_sawPrint >= 0 && _time - _sawPrint < 6 && !PotSongPlaying
                    && run.World.CharacterById(seal.Offer.Child) is { } child)
                {
                    string name = run.PersonName(child.Id);
                    int then = child.AgeAt(seal.Offer.Day, run.World.DaysPerYear);
                    int now = run.World.AgeOf(child);
                    Say(54, !child.IsAlive || now == then
                        ? Loc.F("{0} {1}살 때 찍은 손. 그 옆에는 {2}의 손.", name, then, run.PersonName(seal.Offer.To))
                        : Loc.F("{0} {1}살 때의 손도장. 올해로 벌써 {2}살이다.", name, then, now));
                }
            }
            return;
        }

        float s = GrainScale, age = _time - g.Start;
        bool near = AtSealTable(g);
        Vector2 hero = FieldPoint(_hero, offset);
        Vector2 desk = FieldPoint(g.Desk, offset) + new Vector2(-6, -22) * s;
        var person = g.Rice is { } rice ? run.World.CharacterById(rice.Seal.Offer.To) : run.World.GovernorOf(_region);
        if (_sprites != null && person != null && (g.Rice != null || g.Route != null))
        {
            var feet = desk + new Vector2(-22, -3) * s;
            var (sheet, src) = FieldPersonArt(run.World, person.Culture, person, 0, false, false);
            if (sheet != null)
            {
                WorldContactShadow.Draw(this, feet, PersonScale);
                DrawTextureRectRegion(sheet, PersonDestination(feet), src, new Color("#ffedcb"));
            }
        }
        DrawSealDesk(desk, s, age, near);
        g.First = g.Second = default;
        if (g.Rice is { } q)
        {
            var o = q.Seal.Offer;
            Vector2 letter = hero + new Vector2(14, -16) * s;
            if (g.Bought == null) DrawChildPrint(letter, 0.86f * s, age, true);
            else
            {
                float move = UiFx.Still || GameOptions.LowGraphics ? 1 : Mathf.SmoothStep(0, 1, Mathf.Min(1, age * 3));
                DrawFamilyPrint(letter.Lerp(desk + new Vector2(0, -24) * s, move), 0.94f * s, g.Bought.Value ? q.Bags : 0, age);
            }
            if (q.Bags > 0 && g.Bought != false)
                DrawGrainScale(desk + new Vector2(44, 3) * s, hero + new Vector2(20, 1) * s, age, q.Bags, g.Bought == true, s);
            if (!near) return;
            if (g.Bought is bool bought)
            {
                Say(54, Loc.F("{0} “내 손도 옆에 찍어 두면 같이 걷는 것 같겠지.”", run.PersonName(o.To)));
                Say(Height - 38, bought ? Loc.F("쌀 {0}섬을 실었다   다음 길은 {1}    Esc  돌아가기", q.Bags, run.RegionName(o.Archive))
                    : Loc.T("손도장만 건넸다. 장터의 쌀은 그대로다.    Esc  돌아가기"));
            }
            else
            {
                Say(54, Loc.F("“{0}의 손이오? 이 매듭은 틀림없이 {1} 솜씨요.”", run.PersonName(o.Child), run.PersonName(o.From)));
                if (q.Bags > 0)
                {
                    g.First = Say(Height - 38, Loc.F("E  손도장 전하고 남는 쌀 {0}섬을 {1}냥에 사기", q.Bags, q.Silver));
                    g.Second = Say(Height - 15, Loc.T("2  손도장만 전하기    Esc  보류"));
                }
                else g.First = Say(Height - 38, Loc.T("E  손도장만 전하기    Esc  보류"));
            }
            return;
        }

        DrawGrainHearth(FieldPoint(g.Pot, offset) + HearthOffset, age, true, s);
        Vector2 watch = desk + new Vector2(22, 2) * s;
        if (_sprites != null && run.World.ArmyLedBy(g.Hero) is { Strength: > 0 } army)
        {
            var unit = army.Squads.First(squad => squad.Count > 0).Unit;
            var guard = _sprites.ForDirectionalUnit(unit, false) ?? _sprites.ForUnit(unit);
            if (guard != null)
            {
                WorldContactShadow.Draw(this, watch, PersonScale);
                DrawTextureRectRegion(guard, PersonDestination(watch), _sprites.FrameRect(0, guard, army.Id), new Color("#ffeece"));
            }
        }
        Vector2 bowl = (near ? watch : hero) + new Vector2(-10, -13) * s;
        void Stripe(int x, int y, int w, int h, string color) =>
            DrawRect(new Rect2((bowl + new Vector2(x, y) * s).Round(), new Vector2(w, h) * s), new Color(color));
        Stripe(-4, -2, 8, 3, "#713d32");
        Stripe(-3, -3, 6, 2, "#fff0bc");
        Stripe(-3, 0, 6, 2, "#da8657");
        int lift = UiFx.Still || GameOptions.LowGraphics ? 1 : (int)(age * 5) % 4;
        Stripe(-2, -6 - lift, 1, 2, "#fffadeb2");
        Stripe(1, -9 + lift, 1, 2, "#fffadeb2");
        if (!near) return;
        if (run.World.SagaWaits(g.Entry))
        {
            DrawHeirLetter(desk + new Vector2(0, -19) * s, s, age, true);
            Say(54, Loc.T("“제 밥도 남겨 두셨네요. 정란이 나리를 찾던데요.”"));
            g.First = Say(Height - 38, Loc.T("E  정란의 편지 읽기    Esc  나중에"));
        }
        else if (g.Route is { } route && run.SealReady(route.Army))
        {
            DrawHeirLetter(hero + new Vector2(-14, -14) * s, s, age, true);
            DrawChildPrint(desk + new Vector2(-3, -24) * s, 0.9f * s, age, true);
            string parent = run.PersonName(route.From), childName = run.PersonName(route.Child);
            Say(54, run.World.CharacterById(route.To)!.Sex == Sex.Male
                ? Loc.F("{0} “아빠한테도 보여 줘요. 우리 {1} 손이에요.”", parent, childName)
                : Loc.F("{0} “엄마한테도 보여 줘요. 우리 {1} 손이에요.”", parent, childName));
            Say(Height - 38, Loc.F("{0} 가는 길에 {1}의 {2}에게", run.RegionName(route.Archive),
                run.RegionName(route.Destination), run.PersonName(route.To)));
            g.First = Say(Height - 15, Loc.F("E  손도장 맡고 {0}명 행군    Esc  보류", run.World.ArmyById(route.Army)!.Strength));
        }
        else Say(54, Loc.T("“다 식기 전에 먹을게요. 고맙습니다.”    Esc  돌아가기"));
    }
}
