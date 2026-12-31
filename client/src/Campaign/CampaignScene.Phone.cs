using Godot;
using Hanul.Client.Story;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>Read the same campaign and dispatch the same gated commands as the desktop dock.</summary>
public partial class CampaignScene
{
    internal bool PhoneCovered { get; set; }
    private float _phoneSpan;
    private bool _phoneCentred;
    internal ProloguePlayer? PhoneIntroduction => _prologue is { Playing: true } ? _prologue : null;
    internal bool PhoneHero => _run?.HeroMode == true;
    internal bool PhoneWalking => ExploringLocally;
    internal bool PhoneTown => _townView is { Active: true };
    internal bool PhoneMap => !PhoneWalking && PhoneIntroduction == null && !PhoneHasPanel && !PhoneBattle;
    internal bool PhoneHasPanel => PhoneIntroduction == null &&
        ((CampaignPanelOpen && _run?.AutoResolvingBattle is null) || _fieldView is { InteractionOpen: true }
            || _townView is { InnOpen: true });
    internal bool PhoneBattle => _run?.AwaitingBattle != null || _run?.AutoResolvingBattle != null;
    internal bool PhoneResolving => _run?.AutoResolvingBattle != null;
    internal bool PhoneConfirmAuto => _confirmAutoBattle.HasValue;
    internal bool PhoneDefend => _openingSpirit != null && _siegeBrief == null;
    internal bool PhoneTechnique => _encounterTechniqueOption;
    internal bool PhonePledge => _pledgeBrief.HasValue;
    internal bool PhoneMarch => _pickingMarchArmy >= 0;
    internal bool PhonePaused => _run?.Time.Running != true;
    internal int PhoneSpeed => _run?.Time.Level ?? 1;
    internal float PhoneZoom => _zoom;
    internal string PhoneDate => _run?.Clock(World.Tick) ?? "";
    internal string PhoneLeader => _run == null ? "" : PhoneHero ? _run.Hero?.Shown() ?? "" : _run.FactionName(_run.PlayerFaction);
    internal string PhoneHome => _run?.Hero is { } hero && World.LocationOf(hero) is int r && r >= 0 ? _run.RegionName(r) : "";
    internal string PhoneTitle { get; private set; } = "";
    internal string PhoneSubtitle { get; private set; } = "";
    internal string PhoneBody { get; private set; } = "";
    internal string PhoneStatus { get; private set; } = "";
    internal IReadOnlyList<(string Icon, string Value)> PhoneStats { get; private set; } = [];
    internal (string Region, string Us, string Them) PhoneClash { get; private set; } = ("", "", "");
    internal IEnumerable<CommandDock.PhoneAction> PhoneActions => _hudView?.PhoneActions ?? [];

    private void RememberPhoneRegion(string title, string subtitle, IReadOnlyList<(string Icon, string Value)> stats, string body)
        => (PhoneTitle, PhoneSubtitle, PhoneStats, PhoneBody) = (title,subtitle,stats,body);

    internal void PhoneDetails(bool show)
    {
        // Prologue and road reveal depend on the post-draw fence. Do not hide
        // their canvas while the phone reader is showing a painting.
        bool visible = show || PhoneIntroduction != null;
        if (_hudLayer is { } hud && hud.Visible != visible) hud.Visible = visible;
    }

    internal void PhoneCommand(string id)
    {
        if (id == "map.march_target" && PhoneMarch) { CancelMarchTarget(); return; }
        ChooseMapCommand(id);
        if (id == "map.next_army") PhoneCentre();
    }
    internal bool PhoneCan(string id) => _run != null && CommandApplies(id);
    internal void PhoneTime() => _run?.Time.Toggle();
    internal void PhoneFaster() => _run?.Time.SetLevel(PhoneSpeed % 4 + 1);
    internal void PhoneClose() => _UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.Escape });
    internal void PhoneZoomBy(bool closer)
    {
        _followedArmy = -1;
        ZoomAround(MapArea.GetCenter(), closer ? _zoom * ZoomStep : _zoom / ZoomStep);
    }
    internal void PhoneCentre()
    {
        if (_run == null) return;
        if (_selectedArmy >= 0 && _armyPixels.TryGetValue(_selectedArmy, out var at)) _camera = FitFromScreen(at);
        else if (_run.Hero is { } hero && World.LocationOf(hero) is int region && region >= 0) _camera = _regionPixels[region];
        else
        {
            foreach (var army in World.Armies)
            {
                if (!army.IsAlive || !_run.Commands(army) || !_armyPixels.TryGetValue(army.Id, out var place)) continue;
                _camera = FitFromScreen(place);
                break;
            }
        }
        ClampCamera();
    }
    internal Rect2 PhoneWindow(float width)
    {
        if (PhoneWalking && _explorationFocused)
            return new(ExplorationPosition, MapFrame.Size * (ExplorationWidth / TownView.Width));
        if (PhoneMap && (_phoneSpan != width || !_phoneCentred))
        {
            _phoneSpan = width;
            if (!_phoneCentred && _run != null && _regionPixels.Length > 0 && (_armyPixels.Count > 0 || PhoneHero))
            {
                if (!PhoneHero && _selectedArmy < 0) SelectNextArmy();
                PhoneCentre();
                // On a five-continent board the desktop overview fits several hundred
                // settlements. Begin close enough to see and tap the local garrison.
                if (!PhoneHero && World.RegionCount > 16 && _fitScale > 0 && _zoom <= MinZoom)
                {
                    float z = _zoom;
                    while (z < MaxZoom && _fitScale * z < LabelZoom * 2f / 3f) z *= ZoomStep;
                    ZoomAround(MapArea.GetCenter(), z);
                    if (World.ArmyById(_selectedArmy) is { Node: >= 0 } guard)
                    {
                        _camera = _regionPixels[guard.Node];
                        ClampCamera();
                    }
                }
                _phoneCentred = true;
            }
            ClampCamera();
        }
        return MapFrame;
    }
}
