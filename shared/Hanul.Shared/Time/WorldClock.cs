using Hanul.Sim.Campaign;

namespace Hanul.Shared.Time;

/// <summary>Why the world clock stands still besides the player's own pause; several can hold it at once.</summary>
[Flags]
public enum ClockHold
{
    None = 0,

    /// <summary>A court or tale event window waits for an answer.</summary>
    Event = 1,

    /// <summary>A scene of town life (an encounter card) waits for an answer.</summary>
    Encounter = 2,

    /// <summary>A story screen is up: the prologue, the codex, a saga or companion card.</summary>
    Story = 4,

    /// <summary>The hero's month sheet is open.</summary>
    HeroScreen = 8,

    /// <summary>The game menu is open.</summary>
    Menu = 16,

    /// <summary>A battle of the player's waits for them to take the field or let it be fought.</summary>
    Battle = 32,

    /// <summary>The player is deciding whether to leave an unfinished course.</summary>
    TrainingDeparture = 64,
}

/// <summary>
/// The one clock every campaign screen runs on (map, town, wide fields, manor, hero mode): the player's pause, four
/// speeds from walking pace to fast-forward, holds that stop time while something waits for an answer, and a
/// per-frame budget so a slow machine runs the world as fast as it can instead of stuttering. It is presentation
/// only: the simulation sees nothing but ticks stepped one at a time, so the same ticks give the same world at any
/// speed.
/// </summary>
public sealed class WorldClock
{
    /// <summary>Speeds on offer, 1 (walking pace) to 4 (fast-forward).</summary>
    public const int Levels = 4;

    /// <summary>The longest stretch of real time one frame may catch up on, so a hitch never bursts a day through.</summary>
    public const double MaxCatchUpSeconds = 0.25;

    // Campaign ticks per real second at each level. Level 1 is the old "8 ticks every half second" pace: an hour of
    // the day in about nine seconds, a day in under four minutes; each level is four times the one before, so
    // fast-forward runs a day in about three and a half seconds and a month of eight days in half a minute.
    private static readonly int[] Rates = { 16, 64, 256, 1024 };

    private double _owed;
    private double _lag;
    private int _level = 1;

    /// <summary>Real ticks per second a level asks for (level clamped to 1..<see cref="Levels"/>).</summary>
    public static int RateOf(int level) => Rates[Math.Clamp(level, 1, Levels) - 1];

    /// <summary>Set by the scene while the hero is free to walk in town, including between steps.</summary>
    public bool TownWalk { get; set; }

    /// <summary>One real second per campaign minute on foot, matching saved lunches and shift walks.</summary>
    public double RateFor(int level) =>
        TownWalk && level == 1 ? CampaignWorld.TicksPerHour / 60d : RateOf(level);

    /// <summary>The speed the player chose, 1 to <see cref="Levels"/>; it is kept while paused.</summary>
    public int Level
    {
        get => _level;
        private set => _level = Math.Clamp(value, 1, Levels);
    }

    /// <summary>True when the player (or an auto-pause on their behalf) stopped time.</summary>
    public bool PlayerPaused { get; private set; }

    /// <summary>What else holds the clock still right now.</summary>
    public ClockHold Holds { get; private set; }

    /// <summary>
    /// A speed the clock runs at least at, whatever the player chose (the played hero asleep: the night goes by at
    /// <see cref="SleepLevel"/>); 0 for none. Set every frame by the screen that knows.
    /// </summary>
    public int Floor { get; set; }

    /// <summary>The speed a sleeping hero's night passes at.</summary>
    public const int SleepLevel = 3;

    /// <summary>Whether time flows now.</summary>
    public bool Running => !PlayerPaused && Holds == ClockHold.None;

    /// <summary>Player-controlled walking pace. Local movement stays available while the calendar is paused.</summary>
    public int LocalWalkMultiplier => Running ? Level : 1;

    /// <summary>The level time actually flows at: the player's choice or the floor, whichever is faster.</summary>
    public int ActiveLevel => Math.Max(Level, Math.Clamp(Floor, 0, Levels));

    /// <summary>
    /// How far behind the chosen speed the machine falls, 0 (keeping up) to 1, smoothed over about a second; above
    /// a third the time bar says the speed is limited by the machine.
    /// </summary>
    public double Lag => _lag;

    /// <summary>The last reason the clock stopped by itself, kept until time flows again (for the time bar).</summary>
    public AutoPauseKind LastStop { get; private set; }

    /// <summary>How many times the clock stopped by itself (the time bar flashes when it grows).</summary>
    public int Stops { get; private set; }

    /// <summary>Stops time; the chosen speed is kept for when it flows again.</summary>
    public void Pause() => PlayerPaused = true;

    /// <summary>Lets time flow again at the chosen speed (holds still apply).</summary>
    public void Resume()
    {
        PlayerPaused = false;
        LastStop = AutoPauseKind.None;
    }

    /// <summary>Space: pause when flowing, flow when paused.</summary>
    public void Toggle()
    {
        if (PlayerPaused)
        {
            Resume();
        }
        else
        {
            Pause();
        }
    }

    /// <summary>Picks a speed and lets time flow (the keys 1 to 4).</summary>
    public void SetLevel(int level)
    {
        Level = level;
        Resume();
    }

    /// <summary>One speed faster; time flows.</summary>
    public void Faster() => SetLevel(Level + 1);

    /// <summary>One speed slower; time flows.</summary>
    public void Slower() => SetLevel(Level - 1);

    /// <summary>A click on the time bar walks through pause, 1, 2, 3, 4 and back to pause.</summary>
    public void Cycle()
    {
        if (PlayerPaused)
        {
            SetLevel(1);
        }
        else if (Level >= Levels)
        {
            Pause();
        }
        else
        {
            Faster();
        }
    }

    /// <summary>Holds the clock for a reason until <see cref="Release"/> is called with the same reason.</summary>
    public void Hold(ClockHold reason) => Holds |= reason;

    /// <summary>Lets go of a hold; time flows again once nothing holds it and the player has not paused.</summary>
    public void Release(ClockHold reason) => Holds &= ~reason;

    /// <summary>Sets or clears a hold to match a condition the screen checks each frame.</summary>
    public void HoldWhile(ClockHold reason, bool held)
    {
        if (held)
        {
            Hold(reason);
        }
        else
        {
            Release(reason);
        }
    }

    /// <summary>Stops time on the player's behalf because something they asked to be told about happened.</summary>
    public void StopFor(AutoPauseKind kind)
    {
        if (kind == AutoPauseKind.None || PlayerPaused)
        {
            return;
        }

        PlayerPaused = true;
        LastStop = kind;
        Stops++;
    }

    /// <summary>
    /// Runs the ticks owed for <paramref name="delta"/> seconds of real time: <paramref name="step"/> advances the world
    /// one tick and returns false when it must wait (a battle to answer, battles being fought off the main thread);
    /// <paramref name="overBudget"/> says the frame has spent its share. Ticks a frame could not run are dropped, not
    /// carried, so a slow machine runs slower rather than falling ever further behind. Returns the ticks run.
    /// </summary>
    public int Advance(double delta, Func<bool> step, Func<bool> overBudget)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(overBudget);
        if (!Running)
        {
            _owed = 0;
            return 0;
        }

        int level = ActiveLevel;
        // Clamp elapsed time before scaling. Keep the level's ordinary backlog cap:
        // a quarter second on foot is less than one tick and must still accumulate.
        double due = Math.Clamp(delta, 0, MaxCatchUpSeconds) * RateFor(level);
        _owed = Math.Min(_owed + due, RateOf(level) * MaxCatchUpSeconds);
        int owed = (int)_owed;
        int ran = 0;
        bool waiting = false;
        while (ran < owed)
        {
            if (!Running)
            {
                // Something stopped the clock part way (an auto-pause on a happening): the rest of the frame is not owed.
                waiting = true;
                break;
            }

            if (ran > 0 && overBudget())
            {
                break;
            }

            if (!step())
            {
                waiting = true;
                break;
            }

            ran++;
        }

        _owed -= ran;
        if (waiting)
        {
            // The world waits on something (a battle being fought): nothing to catch up on afterwards.
            _owed = 0;
        }
        else if (ran < owed)
        {
            // Out of time this frame: let the rest go and remember the machine fell behind.
            _owed -= owed - ran;
        }

        double behind = owed > 0 && !waiting ? (owed - ran) / (double)owed : 0;
        double weight = Math.Clamp(delta, 0, 1);
        _lag += (behind - _lag) * weight;
        return ran;
    }
}
