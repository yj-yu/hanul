using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Story;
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
        _loreToast = new LoreToast();
        layer.AddChild(_loreToast);
        _loreToast.Opened += lore => OpenCodex(lore);

        _codex = new CodexPanel();
        layer.AddChild(_codex);
        _codex.Closed += ResumeAfterStory;
        _codex.VisitLocated += OpenRoadMap;
        _codex.AnswerRequested += OpenPendingSaga;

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
        _prologue.Play(panels, from, World.StrifeBase);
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

        OpenCodex(-1);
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
