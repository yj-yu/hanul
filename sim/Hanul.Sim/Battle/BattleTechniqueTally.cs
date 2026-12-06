using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

/// <summary>Totals over casts. The same formation or soldier can count again on a later cast.</summary>
public readonly record struct BattleTechniqueTally(int Casts, int EffectiveCasts, int FormationsAffected,
    int SoldiersHit, int CommandersHit, int HealthRestored, int SoldiersTreated = 0)
{
    public BattleTechniqueTally Add(BattleTechniqueTally other) =>
        new(Casts + other.Casts, EffectiveCasts + other.EffectiveCasts, FormationsAffected + other.FormationsAffected,
            SoldiersHit + other.SoldiersHit, CommandersHit + other.CommandersHit, HealthRestored + other.HealthRestored,
            SoldiersTreated + other.SoldiersTreated);
}

public sealed partial class BattleWorld
{
    private const uint TechniqueTallySnapshotTag = 0x594C5454; // TTLY
    private const uint TechniqueTreatmentSnapshotTag = 0x4D4C5954; // TYLM
    private readonly List<(General General, int Slot, BattleAbilityImpact Impact)> _techniquesThisTick = new();

    private void CompleteTechniqueTallies()
    {
        foreach (var (general, slot, impact) in _techniquesThisTick)
        {
            int formations = impact.FormationsAffected;
            int soldiers = impact.UnseenSoldiers;
            int commanders = 0;
            foreach (BattleAbilityTarget target in impact.Targets)
            {
                switch (target.Effect)
                {
                    case BattleAbilityEffect.Strike: soldiers += target.Soldiers; break;
                    case BattleAbilityEffect.Commander: commanders++; break;
                }
            }
            int effective = formations > 0 || soldiers > 0 || commanders > 0 || impact.RecoveredStamina ? 1 : 0;
            var result = new BattleTechniqueTally(1, effective, formations, soldiers, commanders, impact.RestoredHealth, impact.SoldiersTreated);
            general.SetTechniqueTally(slot, general.TechniqueTallyAt(slot).Add(result));
        }
        _techniquesThisTick.Clear();
    }

    // Like the individual ability receipts, these totals describe play and are never read by battle rules.
    private void WriteTechniqueTallies(SimWriter writer)
    {
        var records = new List<(int General, int Slot, BattleTechniqueTally Tally)>();
        foreach (General general in _generals)
        {
            for (int slot = 0; slot < general.Stats.Skills.Count; slot++)
            {
                BattleTechniqueTally tally = general.TechniqueTallyAt(slot);
                if (tally.Casts > 0)
                    records.Add((general.Id, slot, tally));
            }
        }
        if (records.Count == 0)
            return;

        bool hasTreatments = records.Any(record => record.Tally.SoldiersTreated > 0);
        writer.WriteUInt32(hasTreatments ? TechniqueTreatmentSnapshotTag : TechniqueTallySnapshotTag);
        writer.WriteInt32(records.Count);
        foreach (var (general, slot, tally) in records)
        {
            writer.WriteInt32(general);
            writer.WriteInt32(slot);
            writer.WriteInt32(tally.Casts);
            writer.WriteInt32(tally.EffectiveCasts);
            writer.WriteInt32(tally.FormationsAffected);
            writer.WriteInt32(tally.SoldiersHit);
            writer.WriteInt32(tally.CommandersHit);
            writer.WriteInt32(tally.HealthRestored);
            if (hasTreatments)
                writer.WriteInt32(tally.SoldiersTreated);
        }
    }

    private void ReadTechniqueTallies(SimReader reader, bool hasTreatments)
    {
        int count = reader.ReadInt32();
        if (count <= 0 || count > _generals.Length * General.MaxSkills)
            throw new InvalidDataException("Invalid battle technique tally count.");
        for (int i = 0; i < count; i++)
        {
            int general = reader.ReadInt32();
            int slot = reader.ReadInt32();
            var tally = new BattleTechniqueTally(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), hasTreatments ? reader.ReadInt32() : 0);
            if ((uint)general >= (uint)_generals.Length || (uint)slot >= (uint)_generals[general].Stats.Skills.Count
                || _generals[general].TechniqueTallyAt(slot).Casts > 0
                || tally.Casts <= 0 || tally.EffectiveCasts < 0 || tally.EffectiveCasts > tally.Casts
                || tally.FormationsAffected < 0 || tally.SoldiersHit < 0 || tally.CommandersHit < 0 || tally.HealthRestored < 0
                || tally.SoldiersTreated < 0 || tally.SoldiersTreated > tally.HealthRestored)
                throw new InvalidDataException("Invalid battle technique tally.");
            _generals[general].SetTechniqueTally(slot, tally);
        }
    }
}
