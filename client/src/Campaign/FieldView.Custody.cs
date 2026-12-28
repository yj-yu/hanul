using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // A court holds a prisoner until it decides their fate. A local jail
    // sentence expires on a tick. A busy or resting traveller is neither.
    internal bool HeroInCustody => Hero is { } hero &&
        (hero.HeldBy >= 0 || hero.Post == CharacterPost.Prisoner || World.IsJailed(hero));
}

public partial class FieldView
{
    private bool InCustody => _run?.HeroInCustody == true;
    private bool _showingCustody, _pressedInCustody;

    private void BeginCustody(int region)
    {
        // Capture can interrupt a live walk or march. Discard its destination
        // and callback so neither can fire on the first free frame.
        if (JourneyHeader || _region != region)
        {
            _march = null;
            ContactEnemy = null;
            LayOut(region);
        }
        _hero = RegionalArrival(null);
        ResetFieldTrail();
        ResetSortie();
        _sortieCompany = null;
        ReturnLane = null;
        CancelFieldWalk();
        ClearDirections();
        ClearCrossroads();
        ResetGateGuide();
        ClearCarpTrail();
        ResetMoonTrail();
        CloseFieldActivities();
        LeavePassage();
        if (CardOpen) CloseCard();
        if (RoadCardOpen) CloseRoadCard();
        _memorialCard?.Close();
        _huntCard?.Close();
        _shoreDepartureCard?.Close();
        _guide = null;
        _moving = false;
        _nearGate = false;
        _nearSite = null;
        _nearExit = null;
        _rackQuote = null;
    }

    private bool HandleCustodyKey(InputEventKey key)
    {
        if (CanAdjustCamera && (_spatial!.HandleOrbitKey(key) || _spatial.HandleFieldZoomKey(key))) return true;
        if (key.Keycode == Key.Escape)
        {
            if (!key.Echo) Leave();
            return true;
        }
        if (key.Keycode is Key.E or Key.Enter or Key.KpEnter)
        {
            if (key is { Pressed: true, Echo: false, ShiftPressed: false, AltPressed: false, CtrlPressed: false,
                    MetaPressed: false } && AcceptsWorldInput && !InteractionOpen && !_postcardFrame)
                TryMeetCompanion(null);
            return true;
        }
        // Keep the campaign clock, journal and system shortcuts. Modified
        // company and road numbers must never change the clock speed.
        if (key.Keycode is >= Key.Key1 and <= Key.Key9)
            return key.CtrlPressed || key.AltPressed || key.ShiftPressed || key.MetaPressed;
        if (key.ShiftPressed && key.Keycode == Key.Q) return true;
        if (KeyMap.Hotkeys.IsCampaignShiftCommand(key)) return false;
        return key.Keycode is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right
            or Key.V or Key.F or Key.G or Key.R or Key.M;
    }

    private void ShowCustody(CampaignRun run, Character hero)
    {
        bool en = Loc.IsEnglish;
        string state, wait;
        if (hero.HeldBy >= 0 || hero.Post == CharacterPost.Prisoner)
        {
            state = hero.HeldBy >= 0 ? Loc.F("{0}의 포로", run.FactionName(hero.HeldBy)) : en ? "Prisoner" : "포로";
            wait = en ? "Awaiting your captors’ decision" : "포승에 묶여 처분을 기다린다";
        }
        else
        {
            int ticks = run.World.LifeOf(hero.Id)!.JailedUntil - run.World.Tick;
            int hours = (ticks + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
            state = en ? "In jail" : "옥중";
            wait = en ? $"Release in {hours} h" : $"출옥까지 {hours}시간";
        }
        string controls = run.Time.PlayerPaused
            ? en ? "Space Resume   1–4 Speed   Esc Map" : "Space 시간 진행   1~4 속도   Esc 지도"
            : en ? "Space Pause   1–4 Speed   Esc Map" : "Space 정지   1~4 속도   Esc 지도";
        SetFieldHeader(run.RegionName(_region), state, controls, UiPalette.Gold, wait);
        SetFieldAction(InteractionOpen ? null : CaptiveFriendHint() ?? wait);
    }
}
