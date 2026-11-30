using Hanul.Sim.Battle;
using Hanul.Sim.Core;

namespace Hanul.Client.Session;

/// <summary>
/// Where the battle scene gets its world from: a local simulation against the AI, or a lockstep client
/// following a server. The scene samples input once per simulated tick and renders whatever world it sees.
/// </summary>
public interface IBattleSession : IDisposable
{
    /// <summary>True once a world exists to draw; online sessions are not ready until the welcome arrives.</summary>
    bool Ready { get; }

    BattleWorld World { get; }

    BattleSetup Setup { get; }

    /// <summary>Side this player commands; -1 when spectating.</summary>
    int LocalSide { get; }

    /// <summary>General this player controls; -1 when spectating or when the AI drives (autoplay).</summary>
    int LocalGeneralId { get; }

    ulong LastHash { get; }

    /// <summary>One line for the HUD: mode, latency, sync state.</summary>
    string Status { get; }

    /// <summary>False while an autopilot plays for the user.</summary>
    bool AcceptsInput { get; }

    /// <summary>How far the clock is into the next tick, 0..1, so the scene can interpolate positions between ticks.</summary>
    float TickFraction { get; }

    /// <summary>Advances as far as this session may; <paramref name="sampleInput"/> is called once per tick that needs the player's input.</summary>
    void Update(double delta, Func<GeneralInputCommand> sampleInput);

    /// <summary>True when the battle's clock is the player's to stop and slow (a local battle, never an online one).</summary>
    bool CanPause => false;

    /// <summary>True while the clock is stopped for a tactical pause; orders given now wait for it to run again.</summary>
    bool Paused => false;

    /// <summary>How fast the clock runs: 1 normal, below 1 slow motion, above 1 hurried.</summary>
    double Speed => 1.0;

    /// <summary>Stops or restarts the clock; ignored where <see cref="CanPause"/> is false.</summary>
    void SetPaused(bool paused)
    {
    }

    /// <summary>Sets how fast the clock runs; ignored where <see cref="CanPause"/> is false.</summary>
    void SetSpeed(double speed)
    {
    }

    /// <summary>Queues a squad command from the player. Tick, player and sequence are filled in by the session.</summary>
    void Submit(SimCommand command);
}
