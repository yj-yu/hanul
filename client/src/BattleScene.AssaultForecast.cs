using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private readonly List<SiegeGuardMarch> _assaultGuardMarches = new();
    private readonly List<FixVec2> _assaultEntryRoute = new();
    private readonly List<int> _assaultForecastSelection = new();
    private readonly SiegeAssaultRace?[] _assaultRaces = new SiegeAssaultRace?[3];
    private int _assaultRaceTick = int.MinValue / 2;

    private void UpdateAssaultEntryForecasts(bool canOrder, IReadOnlyList<Squad> selected, bool newBattle)
    {
        bool selectionChanged = !_assaultForecastSelection.SequenceEqual(selected.Select(squad => squad.Id));
        if (!canOrder)
        {
            Array.Clear(_assaultRaces);
            _assaultRaceTick = int.MinValue / 2;
        }
        else if (newBattle || selectionChanged || World.Tick - _assaultRaceTick >= SimClock.BattleTicksPerSecond / 2)
        {
            PlanAssaultEntryForecasts(selected);
        }

        foreach (SiegeSector sector in Sectors)
        {
            Label note = _reliefNotes[(int)sector];
            SiegeAssaultRace? race = _assaultRaces[(int)sector];
            note.Visible = race.HasValue;
            if (race is not { } shown)
                continue;

            int ours = Fix64.Ceiling(shown.AttackSeconds).FloorToInt();
            note.Text = Loc.F("선봉 진입 약 {0}초 / 확인된 수비 {1}명", ours, shown.VisibleDefendersAtEntry);
            string timing = shown.GuardFirst ? Loc.T("적 예비대가 먼저 도착할 전망") : shown.AttackFirst
                ? Loc.T("아군 선봉이 먼저 들어갈 전망") : Loc.T("아군과 적 예비대가 비슷하게 도착할 전망");
            note.TooltipText = shown.GuardSeconds is { } guardArrival
                ? Loc.F("첫 적 예비대 도착 약 {0}초", Fix64.Ceiling(guardArrival).FloorToInt()) + "\n" + timing + "\n"
                : string.Empty;
            note.TooltipText += Loc.T("현재 경로를 따라 교전 없이 이동할 때의 예상");
            _siegeRows[(int)sector].TooltipText += "\n" + note.Text + "\n" + note.TooltipText;
            note.AddThemeColorOverride("font_color", shown.GuardFirst ? UiPalette.Vermilion
                : shown.AttackFirst && shown.VisibleDefendersAtEntry == 0 ? UiPalette.Jade
                : shown.VisibleDefendersAtEntry > 0 ? UiPalette.GoldHi : UiPalette.CreamLo);
        }
    }

    private void PlanAssaultEntryForecasts(IReadOnlyList<Squad> selected)
    {
        _assaultRaceTick = World.Tick;
        _assaultForecastSelection.Clear();
        _assaultForecastSelection.AddRange(selected.Select(squad => squad.Id));
        World.ObserveSiegeGuardMarches(_assaultGuardMarches);
        Array.Clear(_assaultRaces);
        var candidates = AssaultCandidates(selected).Where(squad =>
            !_siegeManeuvers.TryGetValue(squad.Id, out SiegeManeuver order) || (!order.Crossing && !order.Withdrawing)).ToArray();
        foreach (SiegeSector sector in Sectors)
        {
            int index = (int)sector;
            foreach (Squad squad in candidates)
            {
                if (sector == SiegeSector.Gate && GateAssaultAlreadyAssigned(squad, automatic: selected.Count == 0))
                    continue;
                if (SiegeOrders.ForecastAssaultRace(World, sector, squad, _assaultGuardMarches, _assaultEntryRoute) is { } race
                    && (_assaultRaces[index] is not { } first || race.AttackSeconds < first.AttackSeconds))
                    _assaultRaces[index] = race;
            }
        }
    }
}
