using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private sealed class VeinScene(FieldSite altar, int region, int hero, Vector2 jar, Vector2 purse, float start)
    {
        public readonly FieldSite Altar = altar;
        public readonly int Region = region, Hero = hero;
        public readonly Vector2 Jar = jar, Purse = purse;
        public float Start = start;
        public CampaignRun.VeinOffer? Offer;
        public CampaignRun.VeinOffer? Escort;
        public CampaignRun.VeinReply? Reply;
        public bool? Memory;
        public Rect2 JarHit, PurseHit, AnswerHit;
        public Vector2 JarCentre, PurseCentre;
        public bool? Answer;
        public int Tick;
        public bool Hungry;
    }

    private VeinScene? _vein;

    private void EndVein()
    {
        if (_vein == null) return;
        StopPulseSong();
        _vein = null;
    }

    private bool BeginVein(FieldSite site, bool visiting)
    {
        if (_run is not { } run || run.Explorer is not { } ex || _way >= 0 || Peek
            || ex.Sites[site.Id] != (visiting ? SiteKnowledge.Found : SiteKnowledge.Visited)) return false;
        bool? memory = run.VeinMemory(site.Id);
        var offer = memory == null ? run.VeinAt(site.Id) : null;
        if (offer == null && memory == null) return false;

        // Both places must be reachable before asking the player to take a side.
        Vector2? Station(float side)
        {
            foreach (float angle in new[] { 0.38f, 0.04f, 0.76f, -0.45f, 1.08f, -0.85f })
            {
                Vector2 place = site.Feet + new Vector2(side * Mathf.Cos(angle), Mathf.Sin(angle)) * 56;
                if (Walkable(place) && CanWalkStraight(_hero, place)) return place;
            }
            // On a later visit the place only holds a memory. Nothing needs to be reached.
            return memory != null ? ClosestFieldFooting(site.Feet + new Vector2(side * 36, 12)) : null;
        }
        if (Station(-1) is not { } jar || Station(1) is not { } purse) return false;
        if (visiting)
        {
            // Resolve the actual shrine once. The book is a discovery, not a scripted drop.
            if (run.VisitWithBird(site.Id) == null)
            {
                Toast(Loc.T("잠시 뒤에 다시 찾아오게."));
                return true;
            }
            offer = run.VeinAt(site.Id);
            if (offer == null || !run.KnowsMountainHymn)
            {
                RefreshCard();
                return true;
            }
        }
        else if (memory == null && !run.KnowsMountainHymn) return false;

        CloseCard();
        CancelFieldWalk();
        EndVein();
        ResetMoonTrail();
        run.Time.Pause();
        _vein = new VeinScene(site, _region, run.HeroId, jar, purse, _time)
        {
            Offer = offer, Escort = offer, Memory = memory, Tick = run.World.Tick
        };
        PlayPulseSong(memory);
        return true;
    }

    private void TendVein()
    {
        if (_vein is not { } v || _run is not { } run) return;
        if (_way >= 0 || _region != v.Region || run.HeroId != v.Hero || run.Hero is not { IsAlive: true, TravelTo: < 0 }
            || _hero.DistanceSquaredTo(v.Altar.Feet) > 112 * 112 || InteractionOpen)
        {
            EndVein();
            return;
        }
        if (v.Tick == run.World.Tick) return;
        v.Tick = run.World.Tick;
        CheckEmptyBowl(run, v);
        if (v.Offer is { } old && run.VeinAt(v.Altar.Id) != old)
        {
            EndVein();
            Toast(Loc.T("전리품을 나눌 조건이 달라졌습니다."));
        }
        else if (v.Memory != null && run.VeinMemory(v.Altar.Id) != v.Memory) EndVein();
    }

    // Only the living escort speaks about its present stores. A later echo is no forecast.
    private static void CheckEmptyBowl(CampaignRun run, VeinScene v)
    {
        v.Hungry = v.Reply != null && v.Escort is { } guard
            && run.World.ArmyById(guard.Jar.Pool.Army) is { } army && army.General == run.HeroId
            && army.Node == v.Region && run.World.SupplyAtArmyCamp(army, army.Node) is null
            && run.World.ForecastArmyRest(army, 6)?.FirstShortfallTick == (run.World.Day + 1) * CampaignWorld.TicksPerDay;
    }

    private bool? AtVessel(VeinScene v) => _walkTo != null ? null :
        _hero.DistanceSquaredTo(v.Jar) <= 12 * 12 ? true : _hero.DistanceSquaredTo(v.Purse) <= 12 * 12 ? false : null;

    private void WalkToVessel(VeinScene v, bool jar)
    {
        v.Answer = null;
        v.AnswerHit = default;
        WalkToFieldPoint(jar ? v.Jar : v.Purse);
    }

    private void AnswerVessel(VeinScene v)
    {
        if (_run is not { } run || v.Offer is not { } offer || AtVessel(v) is not bool song || v.Answer != song) return;
        if (run.AnswerVein(offer, song) is not { } reply)
        {
            Toast(Loc.T("전리품을 나눌 조건이 달라졌습니다."));
            EndVein();
            return;
        }
        v.Reply = reply;
        v.Offer = null;
        v.Start = _time;
        v.AnswerHit = v.JarHit = v.PurseHit = default;
        ResetMoonTrail();
        CheckEmptyBowl(run, v);
        if (song) PlayPulseSong(true);
        else
        {
            StopPulseSong();
            GameAudio.Play("handleCoins1", -8f, 100);
        }
    }

    private bool VeinKey(InputEventKey key)
    {
        if (_vein is not { } v || InteractionOpen || !AcceptsWorldInput || _way >= 0) return false;
        if (key.Keycode is not (Key.Key1 or Key.Key2 or Key.E or Key.Enter or Key.KpEnter or Key.Escape)) return false;
        if (key.CtrlPressed || key.MetaPressed || key.AltPressed) return false;
        if (key.Echo || key.ShiftPressed) return true;
        if (key.Keycode == Key.Escape)
        {
            CancelFieldWalk();
            EndVein();
        }
        else if (v.Offer == null)
        {
            if (key.Keycode is Key.E or Key.Enter or Key.KpEnter)
            {
                v.Start = _time;
                PlayPulseSong(v.Reply?.Song ?? v.Memory);
            }
        }
        else if (key.Keycode is Key.Key1 or Key.Key2) WalkToVessel(v, key.Keycode == Key.Key1);
        else AnswerVessel(v);
        return true;
    }

    private bool VeinClick(Vector2 pointer)
    {
        if (_vein is not { } v || v.Offer == null) return false;
        if (v.AnswerHit.HasPoint(pointer)) AnswerVessel(v);
        else if (v.JarHit.HasPoint(pointer) || v.JarCentre.DistanceTo(pointer) <= 13) WalkToVessel(v, true);
        else if (v.PurseHit.HasPoint(pointer) || v.PurseCentre.DistanceTo(pointer) <= 13) WalkToVessel(v, false);
        else return false;
        return true;
    }
}
