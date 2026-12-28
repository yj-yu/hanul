using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal SavedShiftWalk? ShiftWalk { get; set; }
    internal IReadOnlyList<SavedSharedBreak> SharedBreaks { get; private set; } = [];

    internal void ShareLunch(SavedInnLunch visit, string trade)
    {
        if (_innLunch is not { } arrival || (visit with { ElapsedMs = arrival.ElapsedMs }) != arrival
            || !visit.Fits(World, HeroId)) return;
        // Repeating the greeting on a paused clock or after loading the
        // chair must not extend the memory or give the worker a second turn.
        SharedBreaks = SavedSharedBreak.Remember(World, HeroId, SharedBreaks,
            new(visit.Hero, visit.Region, visit.Layout, visit.Tick, visit.Serial, visit.Look,
                visit.Home, visit.Work, visit.Inn, trade));
    }

    // Keep the original arrival tick across map visits and saves. Only the
    // part of the walk made with the calendar paused needs a second clock.
    private SavedInnLunch? _innLunch;
    private double _pausedLunchMs;

    internal SavedInnLunch? InnLunch
    {
        get => _innLunch is { } meal && _pausedLunchMs > 0
            ? meal with { ElapsedMs = meal.ElapsedMs + (int)Math.Round(_pausedLunchMs) }
            : _innLunch;
        set
        {
            _innLunch = value;
            _pausedLunchMs = 0;
        }
    }

    internal float AdvanceInnLunch(float delta)
    {
        // The save snapshot already includes paused time on re-entry.
        // Always advance from the original clock, just as a save would.
        if (_innLunch is not { } arrival) return SavedInnLunch.DurationMs / 1000f;
        if (!Time.Running) _pausedLunchMs += delta * 1000d;
        return (float)((arrival.ElapsedAt(World.Tick) + _pausedLunchMs) / 1000d);
    }
}
