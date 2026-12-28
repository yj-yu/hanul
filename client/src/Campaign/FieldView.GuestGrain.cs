using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private sealed class GrainScene(GuestGrainOffer quote, Vector2 scale, Vector2 guard, Vector2 fire, float start)
    {
        public readonly GuestGrainOffer Quote = quote;
        public readonly Vector2 Scale = scale, Guard = guard, Fire = fire;
        public float Start = start;
        public bool? Paid, Preview, Chorus;
        public bool Waiting;
        public Rect2 First, Second, Confirm;
    }

    private GrainScene? _grain;
    private GuestGrainOffer? _grainOffer;
    private int _grainTick = -1;
    private Rect2 _grainInvite;

    private bool WaitingForGrain(GrainScene g) => g.Waiting &&
        _run?.ArmyCampWait(g.Quote.Army) is { Resting: false } wait && wait.Due == (g.Quote.Day + 1) * CampaignWorld.TicksPerDay;

    private void EndGrain()
    {
        if (_grain is { Waiting: true } g && WaitingForGrain(g) && _run != null)
            _run.CancelArmyCampWait();
        LeaveRicePot();
        _grain = null;
        _grainOffer = null;
        _grainInvite = default;
        _grainTick = -1;
    }

    private void TendGrain()
    {
        if (_run is not { } run || _sea || !_hasTown || Peek || InteractionOpen)
        {
            EndGrain();
            return;
        }
        if (_grainTick != run.World.Tick)
        {
            _grainTick = run.World.Tick;
            _grainOffer = _grain?.Paid == null ? run.GrainAtGate() : null;
        }
        ReturnToPot(run);
        if (_grain is not { } g) return;
        if (run.HeroId != g.Quote.Commander || _region != g.Quote.Region ||
            run.World.ArmyById(g.Quote.Army) is not { IsAlive: true, State: ArmyState.Idle } army
            || army.Node != _region || army.General != run.HeroId || run.World.Day > g.Quote.Day + 1
            || (_walkTo == null && _hero.DistanceTo(g.Scale) > 104))
            EndGrain();
        else if (g.Paid == null && _grainOffer != g.Quote)
        {
            EndGrain();
            Toast(Loc.T("곳간 사정이 바뀌었다. 다시 물어보자."));
        }
    }

    private bool GrainInvited => _grain == null && _grainOffer is { } q && q.Region == _region
        && _teaBirds.Count == 0 && (_vein == null || (_vein.Hungry && _time - _vein.Start >= 5.25f));

    private bool? LocalVerse(CampaignRun run)
    {
        foreach (var site in _sites)
            if (run.VeinMemory(site.Id) is bool memory) return memory;
        return null;
    }

    private (Vector2 Centre, Vector2 Guard, Vector2 Fire)? GrainPlaces(bool both)
    {
        // Keep both handoffs on the same dry stretch of ground as the approach.
        foreach (int depth in new[] { 42, 58, 27, 76 })
        {
            Vector2 centre = ClosestFieldFooting(_gate + Vector2.Down * depth);
            Vector2 guard = ClosestFieldFooting(centre + new Vector2(-46, 8));
            Vector2 fire = ClosestFieldFooting(centre + new Vector2(46, 8));
            if (!Walkable(centre) || !Walkable(guard) || !CanWalkStraight(centre, guard)
                || (both && (!Walkable(fire) || !CanWalkStraight(centre, fire)))) continue;
            return (centre, guard, fire);
        }
        return null;
    }

    private void BeginGrain()
    {
        if (!GrainInvited || _run is not { } run || _grainOffer is not { } quote || run.GrainAtGate() != quote) return;
        if (GrainPlaces(quote.CanSponsor) is not { } stops)
        {
            Toast(Loc.T("이곳에서는 거기까지 걸어갈 길이 없다."));
            return;
        }
        if (!WalkToFieldPoint(stops.Centre)) return;
        _grain = new GrainScene(quote, stops.Centre, stops.Guard, stops.Fire, _time)
        {
            Chorus = _vein?.Reply?.Song ?? LocalVerse(run)
        };
        EndVein();
        LeaveRicePot();
        ResetMoonTrail();
        run.Time.Pause();
        _grainInvite = default;
    }

    private bool? AtSack(GrainScene g) => _walkTo != null ? null :
        _hero.DistanceTo(g.Guard) <= 12 ? false : g.Quote.CanSponsor && _hero.DistanceTo(g.Fire) <= 12 ? true : null;

    private void ChooseGrain(GrainScene g, bool sponsor)
    {
        if (g.Paid != null || (sponsor && !g.Quote.CanSponsor)) return;
        g.Preview = null;
        g.Confirm = default;
        WalkToFieldPoint(sponsor ? g.Fire : g.Guard);
    }

    private void ConfirmGrain(GrainScene g)
    {
        if (_run is not { } run) return;
        if (g.Paid != null)
        {
            if (WaitingForGrain(g))
                run.Time.Resume();
            else g.Waiting = run.WaitForGrainMidnight(g.Quote);
            return;
        }
        if (AtSack(g) is not bool sponsor || g.Preview != sponsor) return;
        if (!run.BuyGuestGrain(g.Quote, sponsor))
        {
            EndGrain();
            Toast(Loc.T("곳간 사정이 바뀌었다. 다시 물어보자."));
            return;
        }
        g.Start = _time;
        g.Paid = sponsor;
        g.First = g.Second = g.Confirm = default;
        GameAudio.Play("handleCoins1", -8f, 100);
    }

    private bool GrainKey(InputEventKey key)
    {
        if (!AcceptsWorldInput || _way >= 0 || InteractionOpen || key.MetaPressed || key.AltPressed || key.ShiftPressed)
            return false;
        if (key.CtrlPressed)
        {
            if (key.Keycode != Key.E) return false;
            if (_grain != null || _potSinging >= 0) return true;
            if (!GrainInvited) return !key.Echo && ApproachRicePot(null);
            if (!key.Echo) BeginGrain();
            return true;
        }
        if (_grain is not { } g) return false;
        if (key.Keycode == Key.Escape)
        {
            CancelFieldWalk();
            EndGrain();
        }
        else if (g.Paid == null && key.Keycode is Key.Key1 or Key.Key2) ChooseGrain(g, key.Keycode == Key.Key2);
        else if (key.Keycode is Key.E or Key.Enter or Key.KpEnter)
        {
            if (!key.Echo && g.Confirm.Size.X > 0) ConfirmGrain(g);
        }
        else return false;
        return true;
    }

    private bool GrainClick(Vector2 p)
    {
        if (!AcceptsWorldInput || _way >= 0 || InteractionOpen) return false;
        if (ApproachRicePot(p)) return true;
        if (GrainInvited && _grainInvite.HasPoint(p)) BeginGrain();
        else if (_grain is not { } g) return false;
        else if (g.Confirm.HasPoint(p)) ConfirmGrain(g);
        else if (g.Paid != null) return false;
        else if (g.First.HasPoint(p) || (FieldPoint(g.Guard, -_camera) + new Vector2(-24, -6) * GrainScale).DistanceTo(p) <= 18) ChooseGrain(g, false);
        else if (g.Quote.CanSponsor && (g.Second.HasPoint(p) || (FieldPoint(g.Fire, -_camera) + HearthOffset).DistanceTo(p) <= 22))
            ChooseGrain(g, true);
        else return false;
        return true;
    }

    private void DrawGrain(Vector2 offset)
    {
        if (_run is not { } run || InteractionOpen || _postcardFrame || _way >= 0) return;
        DrawRicePot(offset);
        if (GrainInvited && _grainOffer is { } offer)
        {
            _grainInvite = BirdCaption(new Vector2(Width / 2, Height - (_vein != null ? 61 : 38)),
                "Ctrl+E  " + Loc.F("자정 배급이 모자란다   성문에서 태수 {0} 만나기", run.PersonName(offer.Governor)));
        }
        if (_grain is not { } g || run.World.ArmyById(g.Quote.Army) is not { } army
            || run.World.CharacterById(g.Quote.Governor) is not { } governor) return;
        var q = g.Quote;
        float age = _time - g.Start;
        float s = GrainScale;
        Vector2 counter = FieldPoint(g.Scale, offset) + new Vector2(3, -22) * s;
        Vector2 carrier = FieldPoint(g.Guard, offset) + new Vector2(-24, -6) * s;
        if (_sprites != null)
        {
            var feet = counter + new Vector2(-20, -5) * s;
            var (sheet, src) = FieldPersonArt(run.World, governor.Culture, governor, 0, false, false);
            if (sheet != null)
            {
                WorldContactShadow.Draw(this, feet, PersonScale);
                DrawTextureRectRegion(sheet, PersonDestination(feet), src, new Color("#ffedcb"));
            }
            var unit = army.Squads.First(squad => squad.Count > 0).Unit;
            var guard = _sprites.ForDirectionalUnit(unit, false) ?? _sprites.ForUnit(unit);
            if (guard != null)
            {
                WorldContactShadow.Draw(this, carrier, PersonScale);
                DrawTextureRectRegion(guard, PersonDestination(carrier), _sprites.FrameRect(0, guard, q.Army), new Color("#ffeece"));
            }
        }
        g.Preview = AtSack(g);
        DrawGrainScale(counter, carrier, age, q.Bags(g.Paid ?? g.Preview ?? false), g.Paid != null, s);
        if (q.CanSponsor || run.World.GrainHearthDays(q.Commander, q.Region) > 0)
            DrawGrainHearth(FieldPoint(g.Fire, offset) + HearthOffset, age, run.World.GrainHearthDays(q.Commander, q.Region) > 0, s);

        Rect2 Say(int y, string text) => BirdCaption(new Vector2(Width / 2, y), text);
        g.Confirm = default;
        string name = run.PersonName(q.Governor);
        if (g.Paid == null)
        {
            Say(48, q.CanSponsor ? Loc.F("{0} “아이들 밥값을 맡기면 한 섬 더 살 수 있게 해 드리지.”", name)
                : Loc.F("{0} “보초들 몫을 빼면 오늘 밤 먹을 만큼만 팔 수 있소.”", name));
            g.First = BirdCaption(new Vector2(q.CanSponsor ? 150 : Width / 2, Height - 39),
                Loc.F("1   군량 {0}섬   {1}냥", q.Bags(false), q.Cost(false)));
            if (q.CanSponsor) g.Second = BirdCaption(new Vector2(330, Height - 39),
                Loc.F("2   아이들 한 달 밥값과 {0}섬   {1}냥", q.Bags(true), q.Cost(true)));
            if (g.Preview is bool choice)
                g.Confirm = Say(Height - 15, Loc.F("E  내 은전 {0}냥 중 {1}냥 건네기     Esc  보류", run.Hero!.Silver, q.Cost(choice)));
            else Say(Height - 15, Loc.F("내 은전 {0}냥   곁으로 가서 E로 결정   Esc  보류", run.Hero!.Silver));
            return;
        }
        bool midnight = run.World.Day > q.Day;
        string voice = g.Paid == true && (age < 3 || midnight)
            ? Loc.T("“아저씨, 내일도 이 자리에서 밥 먹어요?”")
            : g.Chorus == false ? Loc.T("“정말 사 오셨군요. 저도 한 소절 보태도 됩니까?”")
            : g.Chorus == true ? Loc.T("“다들 그 노래를 부릅니다. 쌀을 씻을 때도요.”")
            : Loc.T("“성벽 위 보초 몫도 남겨 뒀습니다.”");
        Say(48, voice);
        Say(Height - 39, midnight
            ? Loc.F("자정 배급 뒤   병력 {0}명   남은 군량 {1:0.##}일분", army.Strength, army.Food.ToDouble())
            : Loc.F("군량 {0}섬을 실었다   내 은전 {1}냥   마을의 은혜 {2}", q.Bags(g.Paid.Value), run.Hero!.Silver, run.World.GratitudeOf(q.Commander, q.Region)));
        if (midnight) Say(Height - 15, Loc.T("Esc  성문을 떠난다"));
        else if (WaitingForGrain(g) && run.Time.Running)
            Say(Height - 15, Loc.T("쌀을 안치는 중   4  빠르게    Esc  기다림 중단"));
        else g.Confirm = Say(Height - 15, Loc.T("E  자정 배급까지 기다리기    Esc  떠나기"));
    }
}
