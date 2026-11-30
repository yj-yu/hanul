using System.Collections.Generic;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>
/// Keeps the chronicle short: news of the same kind from other courts on one day folds into its first line with a count
/// ("and 3 more like it"), and a clash between two armies not ours is told only by its outcome.
/// </summary>
public sealed partial class CampaignRun
{
    /// <summary>The line each kind of other courts' news took today, and how many more of it have come since.</summary>
    private readonly Dictionary<CampaignEventKind, (int Line, string First, int More)> _today = new();

    private int _todayDay = -1;

    private void Record(CampaignEvent e)
    {
        if (e.Kind == CampaignEventKind.BattleOpened && !Ours(e.ArmyA) && !Ours(e.ArmyB))
        {
            return;
        }

        string line = Describe(e);
        int day = e.Tick / CampaignWorld.TicksPerDay;
        if (day != _todayDay)
        {
            _today.Clear();
            _todayDay = day;
        }

        if (!Routine(e))
        {
            _chronicle.Add(line);
            return;
        }

        if (_today.TryGetValue(e.Kind, out var run) && run.Line >= 0 && run.Line < _chronicle.Count)
        {
            int more = run.More + 1;
            _chronicle[run.Line] = run.First + " " + Loc.F("(이날 같은 소식 {0}건 더)", more);
            _today[e.Kind] = (run.Line, run.First, more);
            return;
        }

        _today[e.Kind] = (_chronicle.Count, line, 0);
        _chronicle.Add(line);
    }

    /// <summary>News that does not touch the player: another court's, about nobody near the hero.</summary>
    private bool Routine(CampaignEvent e) =>
        (e.Faction < 0 || e.Faction != ViewFaction) && !Near(e.CharacterA) && !Near(e.CharacterB) && !Ours(e.ArmyA) && !Ours(e.ArmyB)
        && e.Kind != CampaignEventKind.RegionCaptured;

    private bool Ours(int armyId)
    {
        if (armyId < 0 || World.ArmyById(armyId) is not { } army)
        {
            return false;
        }

        return (ViewFaction >= 0 && army.Faction == ViewFaction) || (HeroId >= 0 && army.General == HeroId);
    }

    private void TrimChronicle()
    {
        int extra = _chronicle.Count - ChronicleLength;
        if (extra <= 0)
        {
            return;
        }

        _chronicle.RemoveRange(0, extra);
        foreach (CampaignEventKind kind in new List<CampaignEventKind>(_today.Keys))
        {
            var run = _today[kind];
            _today[kind] = (run.Line - extra, run.First, run.More);
        }
    }
}
