using Hanul.Shared.Protocol;
using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Client.Session;

/// <summary>Single-player battle: the simulation runs inside the client at 20 Hz against a scripted opponent.</summary>
public sealed class LocalBattleSession : IBattleSession
{
    private const double TickSeconds = 1.0 / SimClock.BattleTicksPerSecond;

    private readonly Simulation<BattleWorld> _simulation;
    private readonly BattleAi _opponent;
    private readonly BattleAi? _autoPilot;
    private double _accumulator;
    private int _sequence;

    public LocalBattleSession(ContentDatabase content, BattleSetup setup, bool autoplay, int localSide = 0)
    {
        ArgumentNullException.ThrowIfNull(content);
        Setup = setup ?? throw new ArgumentNullException(nameof(setup));
        _simulation = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        LocalSide = localSide;
        int enemy = 1 - localSide;
        _opponent = new BattleAi(enemy, playerId: enemy, setup.Seed ^ 0xB2);
        _autoPilot = autoplay ? new BattleAi(localSide, playerId: localSide, setup.Seed ^ 0xA1) : null;
    }

    public bool Ready => true;

    public BattleWorld World => _simulation.World;

    public BattleSetup Setup { get; }

    public int LocalSide { get; }

    public int LocalGeneralId => LocalSide;

    public ulong LastHash => _simulation.LastHash;

    public string Status => _autoPilot is null ? "local" : "local autoplay";

    public bool AcceptsInput => _autoPilot is null;

    public float TickFraction => (float)System.Math.Clamp(_accumulator / TickSeconds, 0.0, 1.0);

    public bool CanPause => true;

    public bool Paused { get; private set; }

    public double Speed { get; private set; } = 1.0;

    public void SetPaused(bool paused) => Paused = paused;

    public void SetSpeed(double speed) => Speed = System.Math.Clamp(speed, 0.125, 4.0);

    public void Update(double delta, Func<GeneralInputCommand> sampleInput)
    {
        ArgumentNullException.ThrowIfNull(sampleInput);
        if (Paused)
        {
            return;
        }

        _accumulator += System.Math.Min(delta * Speed, 0.25 * System.Math.Max(1.0, Speed));
        while (_accumulator >= TickSeconds)
        {
            if (_autoPilot is null)
            {
                Submit(sampleInput());
            }
            else
            {
                foreach (SimCommand command in _autoPilot.Think(World))
                {
                    _simulation.Submit(command);
                }
            }

            foreach (SimCommand command in _opponent.Think(World))
            {
                _simulation.Submit(command);
            }

            // Local battles only read the hash for diagnostics and screenshots.
            _simulation.Advance();
            _accumulator -= TickSeconds;
        }
    }

    public void Submit(SimCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        _simulation.Submit(CommandCodec.Restamp(command, World.Tick, LocalSide, _sequence++));
    }

    public void Dispose()
    {
    }
}
