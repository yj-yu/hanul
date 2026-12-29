using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Story;
using Hanul.Client.Ui;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The map's side of the world saga: the opening prologue, the codex, the saga cards and the lore notices.</summary>
public partial class CampaignScene
{
    private bool _sagaLast;

    private void BuildStory(CanvasLayer layer)
    {
        CampaignRun run = _run!;
        // Loading a job should reveal both towns. Never reframe on a subsequent
        // pan, a Home key reset or a view explicitly requested at launch.
        if (run.CurrentMissionTrail() is { } letter && !Array.Exists(OS.GetCmdlineUserArgs(),
            a => a.StartsWith("--zoom=") || a.StartsWith("--map-") || a.StartsWith("--look=")))
            Ready += () => FrameLocalAtlas(letter.From);

        if (run.ReturnFromRally)
        {
            run.ReturnFromRally = false;
            _enterTown = false;
            _enterFields = true;
        }
        if (_fieldView != null) _fieldView.RallyRequested = offer =>
        {
            if (SceneFade.Busy || CampaignHandoff.Active || run.Hero is not { } hero
                || run.World.QuoteRally(hero) != offer) return;
            run.Time.Pause();
            if (run.AwaitingInitialClaim) run.StepOnce(wait: false);
            if (run.AwaitingBattle != null || run.World.QuoteRally(hero) != offer) return;
            _idleCode.Stop(); // A retained road stays in the tree through the battle.
            Autosave();
            if (CampaignHandoff.OpenRally(run, offer))
                SceneFade.LeaveRoad(this, _fieldView);
        };
        _loreToast = new LoreToast();
        layer.AddChild(_loreToast);
        _loreToast.Opened += lore => OpenCodex(lore);

        _roadTale = new RoadTale
        {
            CanRead = CanReadOnRoad,
            Wide = () => _explorationFocused,
            ShowPassage = () => _townView is { CanReadAtRest: true } || ArmyRoad.Current(run).HasValue,
        };
        layer.AddChild(_roadTale);
        _roadTale.Read += OpenChronicleBeat;

        _codex = new CodexPanel();
        layer.AddChild(_codex);
        _codex.Closed += ResumeAfterStory;
        _codex.VisitLocated += OpenRoadMap;
        _codex.AnswerRequested += OpenPendingSaga;

        if (_fieldView != null) _fieldView.OpenHeirLetter = OpenPendingSaga;
        _sagaCard = new SagaCard();
        layer.AddChild(_sagaCard);
        _sagaCard.Closed += ResumeAfterStory;
        _sagaCard.ReadPressed += OpenChronicleBeat;


        _storyCard = new CompanionStoryCard();
        layer.AddChild(_storyCard);
        _storyCard.Closed += ResumeAfterStory;

        _legendPanel = new LegendPanel();
        layer.AddChild(_legendPanel);

        _prologue = new ProloguePlayer { Visible = false };
        layer.AddChild(_prologue);
        _prologue.Finished += ResumeAfterStory;

        if (run.Autoplay && !_showSaga)
        {
            // The AI's war tells no cards; the codex still keeps everything.
            SagaCard.Catchup(run);
            run.StoriesShown = World.Stories.Count;
        }

    }

    /// <summary>Plays the opening for the player's land: the world, their culture and, for a hero, the road.</summary>
    private void StartPrologue(int from)
    {
        CampaignRun run = _run!;
        ContentId culture = run.Hero is { } hero ? hero.Culture
            : run.PlayerFaction >= 0 && run.PlayerFaction < World.Factions.Count ? World.Factions[run.PlayerFaction].Culture
            : World.Factions[0].Culture;
        IReadOnlyList<ProloguePanel> panels = _content!.PrologueFor(culture, run.HeroMode);
        run.PrologueShown = true;
        if (panels.Count == 0 || _prologue is null)
        {
            return;
        }

        PauseForStory();
        // The first paint can precede the first campaign tick. Never show
        // the default, empty map widgets over the full-screen opening.
        _hudView?.Hide();
        _timeBar?.Hide();
        _prologue.Finished += RevealCampaign;
        _prologue.Play(panels, from, World.StrifeBase);
        void RevealCampaign()
        {
            _prologue.Finished -= RevealCampaign;
            _hudView?.Show();
            ShowTime(0f);
        }

        // Only an ordinary fresh start reaches StartPrologue without an explicit replay.
        // Ready runs after the scene has selected its startup view and queued the first
        // month's sheet, before the tutorial can count a sheet hidden by the prologue.
        if (_prologueFrom < 0 && !_enterFields && !_openHeroScreen && !_heroPlan && !_actFlag)
            Ready += PrepareOpeningWalk;
    }

    // _Ready consumes the handoff. Keep the two explicit setup paths
    // distinct from quick starts, saved games and story replays.
    private int _openingResident = -1;
    private bool _createdTraveller;

    public override void _EnterTree()
    {
        _openingResident = CampaignHandoff.HeroPick;
        _createdTraveller = CampaignHandoff.HeroSetup != null;
    }

    private void PrepareOpeningWalk()
    {
        Ready -= PrepareOpeningWalk;
        if (_prologue is not { Playing: true } || _fieldView is not { Active: false }
            || _run is not { HeroMode: true, Autoplay: false, AwaitingBattle: null,
                Hero: { Follows: < 0 } hero } run
            || World.Tick != 0 || !run.Time.PlayerPaused || run.StationaryTownOf(hero) < 0
            || _menu is { IsOpen: true })
            return;

        if (_openingResident == hero.Id)
        {
            // A garrison commander may already have an army selected. Only walk
            // where the idle garrison and the person really are, never on campaign.
            if (_townView == null || (_selectedArmy >= 0 && _selectedArmy != hero.Army)
                || World.LocationOf(hero) != run.StationaryTownOf(hero)) return;
        }
        else if (run.RulesCourt || hero.Army >= 0 || _selectedArmy >= 0) return;

        // A launch targeting a particular panel, map camera or guided exercise owns its view.
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--hero-setup") continue;
            if (arg is "--first-steps" or "--fight" || arg.StartsWith("--hero-", StringComparison.Ordinal)
                || arg.StartsWith("--map-", StringComparison.Ordinal) || arg.StartsWith("--look=", StringComparison.Ordinal)
                || arg.StartsWith("--zoom=", StringComparison.Ordinal))
                return;
        }

        if (_openingResident != hero.Id && TownSpatialView.ExplorationEnabled)
        {
            float scale = ExplorationWidth / FieldView.Width;
            var pixels = (Vector2)FieldView.OpeningPixels;
            Vector2 border = (pixels - new Vector2(FieldView.Width, FieldView.Height)) * (.5f * scale);
            _prologue.RoadFrame = new Rect2(ExplorationPosition - border, pixels * scale);
            int home = run.StationaryTownOf(hero);
            _prologue.LinkFirstRoad(_content!, _fieldView, run.RegionName(home), World.RegionData(home).Id,
                _createdTraveller ? run.PersonName(hero.Id) : null);
            PrepareWalkCode();
            bool ready = false;
            bool streetReady = false;
            bool PrepareWalk(bool shown)
            {
                if (ready) return true;
                try
                {
                    // Once the hidden street has handed over its floor, spend
                    // subsequent reading frames on one local outfit at a time.
                    if (streetReady)
                        return ready = _townView?.PrepareOpeningResidents(run, _sprites, home) ?? true;
                    bool road = shown || _fieldView.PrepareDeparture(run, _sprites);
                    // Give the first full-size frame to the field. RoadMotion
                    // resumes the hidden street on a subsequent frame.
                    if (road && !shown && _prologue.RevealFirstNight()) return false;
                    bool street = _townView?.PrepareFirstStreet(run, home, road, _sprites) ?? true;
                    if (road && _townView != null) _fieldView.ShareGateFloor(_townView, run.World);
                    streetReady = road && street;
                }
                catch (Exception failure) when (failure is not OutOfMemoryException)
                {
                    // A failed optional pass must never take down the live
                    // landscape on the two final pages.
                    if (!shown && !streetReady)
                    {
                        _prologue.RoadView = null;
                        _fieldView.CancelDeparture();
                    }
                    _townView?.CancelGroundPreparation();
                    GD.PushWarning($"Could not prepare the opening walk: {failure}");
                    ready = true;
                }
                return ready;
            }

            _prologue.PrepareRoad = () => PrepareWalk(false);
            bool showingNewShot = false;
            _prologue.RoadView = shot =>
            {
                var road = _fieldView.OpeningLandscape(run, _sprites, shot);
                showingNewShot = road != null;
                if (_townView != null) _fieldView.ShareGateFloor(_townView, run.World);
                return (road, road == null ? null : _fieldView.OpeningColour);
            };
            // Revealing the field must not reset the separate street pass.
            // Turning back a page just pauses it. Enter and Leave both own
            // live masks again, even if every remaining panel is skipped.
            _prologue.RoadMotion = (shot, delta) =>
            {
                _fieldView.AnimateOpeningLandscape(shot, delta);
                // The first frame also draws the full-size landscape. Don't
                // ask the hidden street to compile another surface on it.
                if (!showingNewShot) PrepareWalk(true);
                showingNewShot = false;
            };
            _prologue.RoadClosed = _fieldView.EndOpeningLandscape;
        }

        // The entire map is behind the opaque story. Do not draw a second
        // landscape or move its camera while we prepare the first walk.
        _openingWalk = true;
        _clip?.Hide();
        _deferredOpeningMonth = _monthPending;
        _monthPending = false;
        _prologue.Finished += OpenFirstGate;
    }

    private bool _deferredOpeningMonth, _openingWalk;
    private CancellationTokenSource? _walkCode;

    private void PrepareWalkCode()
    {
        if (_walkCode != null || !TownSpatialView.ExplorationEnabled) return;
        _walkCode = OpeningWalkCode.Begin();
        if (_walkCode != null) TreeExiting += StopWalkPreparation;
    }

    private void StopWalkPreparation()
    {
        if (_walkCode == null) return;
        TreeExiting -= StopWalkPreparation;
        _walkCode.Cancel();
        _walkCode.Dispose();
        _walkCode = null;
    }

    private void OpenFirstGate()
    {
        StopWalkPreparation();
        _prologue!.Finished -= OpenFirstGate;
        var choice = _prologue.TakeFirstRoad(out var press);
        _openingWalk = false;
        if (!ExploringLocally && !CampaignOverlayOpen && _run is { AwaitingBattle: null, Hero: { } hero } run)
        {
            if (_openingResident != hero.Id)
            {
                EnterMapFields(-1);
                if (_fieldView is { Active: true } field)
                {
                    if (choice.Choice != FirstRoadChoice.None) field.FollowOpeningRoad(choice);
                    _map?.RememberFirstRoad(press);
                }
            }
            else if (run.StationaryTownOf(hero) is >= 0 and var home && World.LocationOf(hero) == home)
            {
                EnterTown();
                if (_townView is { Active: true } town && town.Region == home)
                    town.BeginFirstWalk();
            }

            // Fit the first atlas to the streets the player has just left.
            // Use the same zoom steps as the wheel, once, before any manual pan.
            if (ExploringLocally) FrameLocalAtlas(World.LocationOf(hero));
        }
        // Do not lose the original plan if an event superseded the walk.
        if (!ExploringLocally)
        {
            _townView?.CancelGroundPreparation();
            _clip?.Show();
            _monthPending |= _deferredOpeningMonth;
        }
    }

    private void FrameLocalAtlas(int at)
    {
        if (_zoom != MinZoom || _fitScale <= 0 || (uint)at >= _regionPixels.Length) return;
        while (_fitScale * _zoom < 0.95f && _zoom * ZoomStep <= MaxZoom)
            _zoom *= ZoomStep;
        _camera = _regionPixels[at];
        // On foot the first map is a crossroads. Make room for the roofs
        // on short links without losing a longer exit near the edge. Do
        // not reveal anything about roads beyond the player's knowledge.
        if (_run is { Autoplay: false, Hero: { Army: < 0 } hero } && World.LocationOf(hero) == at)
        {
            Vector2 low = _camera, high = _camera;
            float closest = float.PositiveInfinity;
            foreach (int to in World.TravelLinksOf(at))
            {
                if (!MapKnowsRegion(to)) continue;
                Vector2 exit = _regionPixels[to];
                low = low.Min(exit);
                high = high.Max(exit);
                closest = Math.Min(closest, exit.DistanceTo(_camera));
            }
            if (closest * _zoom < 64 && _zoom < MaxZoom)
            {
                Vector2 room = MapArea.Size - new Vector2(68, 37);
                Vector2 fit = room / (high - low).Max(Vector2.One);
                float local = Math.Min(MaxZoom, Math.Min(fit.X, fit.Y));
                if (local > _zoom)
                {
                    _zoom = Math.Min(local, Math.Max(_zoom, 72f / Math.Max(closest, 1)));
                    Vector2 margin = room * (.5f / _zoom);
                    _camera = _camera.Clamp(high - margin, low + margin);
                }
            }
        }
        ClampCamera();
    }

    private void ToggleCodex()
    {
        if (_codex is null || _run is null)
        {
            return;
        }

        if (_codex.Visible)
        {
            _codex.Close();
            return;
        }

        if (_roadTale is { Visible: true } tale && CanReadOnRoad()) tale.ReadNow();
        else OpenCodex(-1);
    }

    private void OpenCodex(int lore)
    {
        if (_codex is null || _run is null)
        {
            return;
        }

        _court?.Close();
        _realm?.Close();
        PauseForStory();
        _codex.Open(_run, lore);
    }

    private void OpenChronicleBeat(int logIndex)
    {
        if (logIndex < 0 || _codex is null || _run is null)
        {
            return;
        }

        _court?.Close();
        _realm?.Close();
        PauseForStory();
        _codex.OpenBeat(_run, logIndex);
    }

    private void OpenPendingSaga(int logIndex)
    {
        if (_run is not { } run || _sagaCard?.ReopenPending(run, logIndex) != true)
        {
            return;
        }

        _court?.Close();
        _realm?.Close();
        PauseForStory();
        _codex?.Close();
    }

    /// <summary>Opens the codex from a flag: "chronicle", a category's name, or a lore id.</summary>
    private void OpenCodexFor(string what)
    {
        CampaignRun run = _run!;
        if (what == "chronicle")
        {
            PauseForStory();
            _codex!.Open(run, chronicle: true);
            return;
        }

        if (Enum.TryParse(what, ignoreCase: true, out LoreCategory category))
        {
            for (int i = 0; i < World.LoreDefs.Count; i++)
            {
                if (World.LoreDefs[i].Category == category && run.KnowsLore(i))
                {
                    OpenCodex(i);
                    return;
                }
            }
        }

        int lore = ContentId.TryParse(what, out ContentId id) ? World.LoreIndex(id) : -1;
        OpenCodex(lore);
    }

    /// <summary>Opens the saga card for the beats the viewer has not seen, and holds the map still while it is read.</summary>
    private void WatchSaga()
    {
        CampaignRun run = _run!;
        if (_openCodex is { } open)
        {
            // Screenshot tooling: the codex opens on the first frame, after any fast-forward.
            _openCodex = null;
            OpenCodexFor(open);
        }

        if (_openLegends && _legendPanel is not null)
        {
            _openLegends = false;
            _legendPanel.Open(run);
        }

        if (_openStoryCard is { } told && _storyCard is not null && run.HeroMode)
        {
            // Screenshot tooling: a story the first companion (or anyone) tells, shown without entering the war.
            _openStoryCard = null;
            var company = new List<Hanul.Sim.Campaign.People.Character>();
            World.CompanionsOf(run.HeroId, company);
            int teller = company.Count > 0 ? company[0].Id : run.HeroId;
            if (World.StoryIndexOf(ContentId.Parse(told)) >= 0)
            {
                _storyCard.Show(run, new CompanionStory { Person = teller, Hero = run.HeroId, Story = ContentId.Parse(told), ToldDay = World.Day, Status = StoryStatus.Told });
            }
        }

        if (_sagaCard is null || _prologue is { Playing: true } || _codex is { Visible: true })
        {
            return;
        }

        if ((run.Autoplay || _screenshotPath is not null) && !_showSaga)
        {
            SagaCard.Catchup(run);
            run.StoriesShown = World.Stories.Count;
            return;
        }

        if (_sagaLast)
        {
            // Screenshot tooling: skip to the viewer's latest beat, so a question asked late shows at once.
            _sagaLast = false;
            for (int i = run.World.SagaLog.Count - 1; i >= 0; i--)
            {
                if (run.Concerns(run.World.SagaLog[i]))
                {
                    run.SagaShown = i;
                    break;
                }
            }
        }

        // Daily upkeep writes the beat before midnight increments Day.
        // The unread cursor already excludes old saves and past entries.
        // Never advance past a decision, a promise or a replay request.
        if (!_showSaga && _roadTale != null && run.SagaShown < World.SagaLog.Count && CanReadOnRoad())
        {
            while (run.SagaShown < World.SagaLog.Count)
            {
                var entry = World.SagaLog[run.SagaShown];
                if (run.Concerns(entry))
                {
                    var beat = World.SagaBeats[entry.Beat];
                    if (entry.Day < World.Day - 1 || beat.Options.Count != 0 || beat.Quest != null
                        || beat.PromisedVisit || beat.StartsHardship != null || beat.RevealLandmark != null)
                        break;
                    _roadTale.Tell(run, run.SagaShown);
                }
                run.SagaShown++;
            }
        }

        if (_sagaCard.Watch(run))
        {
            PauseForStory();
            return;
        }

        WatchCompanionStories(run);
    }

    /// <summary>Opens the card for a past the hero's companion has just told, once the saga cards are read.</summary>
    private void WatchCompanionStories(CampaignRun run)
    {
        IReadOnlyList<CompanionStory> stories = World.Stories;
        if (_storyCard is null || _sagaCard is { Visible: true } || _storyCard.Visible || !run.HeroMode)
        {
            run.StoriesShown = Math.Min(run.StoriesShown, stories.Count);
            return;
        }

        while (run.StoriesShown < stories.Count)
        {
            CompanionStory story = stories[run.StoriesShown++];
            if (story.Hero == run.HeroId && story.Status == StoryStatus.Told && _storyCard.Show(run, story))
            {
                PauseForStory();
                return;
            }
        }
    }

    private void AnnounceLore(IReadOnlyList<CampaignEvent> events)
    {
        if (_loreToast is null || _run is null || (_run.Autoplay && !_showSaga))
        {
            return;
        }

        foreach (CampaignEvent e in events)
        {
            if (e.Kind != CampaignEventKind.LoreFound)
            {
                continue;
            }

            bool mine = e.CharacterA >= 0 ? _run.HeroMode && e.CharacterA == _run.HeroId : e.Faction >= 0 && e.Faction == _run.ViewFaction;
            if (mine)
            {
                _loreToast.Announce(e.Value, World.LoreDefs[e.Value].Names.Local());
            }
        }
    }

    /// <summary>Holds the clock while a story screen is up; it lets go when the last one closes.</summary>
    private void PauseForStory()
    {
        _explorePanel?.DismissArrival();
        _run?.Time.Hold(ClockHold.Story);
    }

    private void ResumeAfterStory()
    {
        if (!StoryShowing())
        {
            _run?.Time.Release(ClockHold.Story);
        }
    }

    private void ToggleLegends()
    {
        if (_legendPanel is null || _run is null)
        {
            return;
        }

        if (_legendPanel.Visible)
        {
            _legendPanel.Close();
            return;
        }

        _legendPanel.Open(_run);
    }

    /// <summary>The towns where legends are told: the viewer's own always, everyone's while the legends panel is open.</summary>
    private void DrawLegends(CanvasItem canvas)
    {
        CampaignRun run = _run!;
        bool all = _legendPanel is { Visible: true };
        int own = run.LegendPatron?.Id ?? -1;
        if (!all && own < 0)
        {
            return;
        }

        float pulse = 0.75f + 0.25f * Mathf.Sin((float)Time.GetTicksMsec() / 380f);
        foreach (SpreadLegend legend in World.SpreadLegends)
        {
            bool mine = legend.Subject == own;
            if (!mine && !all)
            {
                continue;
            }

            Color colour = mine ? new Color(1f, 0.82f, 0.35f, 0.9f * pulse) : LegendColour(legend.Subject);
            foreach (int region in legend.Regions)
            {
                if (region >= _regionPixels.Length)
                {
                    continue;
                }

                Vector2 p = Screen(_regionPixels[region]) + new Vector2(11, 3);
                if (!MapFrame.HasPoint(p))
                {
                    continue;
                }

                canvas.DrawCircle(p, mine ? 4f : 3.2f, Ink);
                canvas.DrawCircle(p, mine ? 3f : 2.3f, colour);
                if (region == legend.Origin)
                {
                    canvas.DrawArc(p, 5.6f, 0f, Mathf.Tau, 14, colour, 1f);
                }
            }
        }
    }

    private static Color LegendColour(int subject)
    {
        float hue = ((subject * 47) % 360) / 360f;
        return Color.FromHsv(hue, 0.45f, 0.95f, 0.85f);
    }
}
