using Hanul.Sim.Content;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

/// <summary>Totals over casts. The same formation or soldier can count again on a later cast.</summary>
public readonly record struct BattleTechniqueTally(int Casts, int EffectiveCasts, int FormationsAffected,
    int SoldiersHit, int CommandersHit, int HealthRestored, int SoldiersTreated = 0,
    int SteadiedFormations = 0, int WaveringThresholdCrossings = 0, int RoutThresholdCrossings = 0, int DecisiveCasts = 0,
    int SevereWoundsCleared = 0, int ChargeHitsWeakened = 0, int ChargeDamagePrevented = 0)
{
    public BattleTechniqueTally Add(BattleTechniqueTally other) =>
        new(Casts + other.Casts, EffectiveCasts + other.EffectiveCasts, FormationsAffected + other.FormationsAffected,
            SoldiersHit + other.SoldiersHit, CommandersHit + other.CommandersHit, HealthRestored + other.HealthRestored,
            SoldiersTreated + other.SoldiersTreated, SteadiedFormations + other.SteadiedFormations,
            WaveringThresholdCrossings + other.WaveringThresholdCrossings, RoutThresholdCrossings + other.RoutThresholdCrossings,
            DecisiveCasts + other.DecisiveCasts, SevereWoundsCleared + other.SevereWoundsCleared,
            ChargeHitsWeakened + other.ChargeHitsWeakened, ChargeDamagePrevented + other.ChargeDamagePrevented);
}

public sealed partial class BattleWorld
{
    private const uint TechniqueTallySnapshotTag = 0x594C5454; // TTLY
    private const uint TechniqueTreatmentSnapshotTag = 0x4D4C5954; // TYLM
    private const uint TechniqueMoraleSnapshotTag = 0x4D525954; // TYRM
    private const uint TechniqueTriageSnapshotTag = 0x47525954; // TYRG
    private const uint TechniqueChargeSnapshotTag = 0x48435954; // TYCH
    private readonly List<(General General, int Slot, BattleAbilityImpact Impact)> _techniquesThisTick = new();

    private void CompleteTechniqueTallies()
    {
        foreach (var (general, slot, impact) in _techniquesThisTick)
        {
            int formations = impact.FormationsAffected;
            int soldiers = impact.UnseenSoldiers;
            int commanders = 0;
            int steadied = 0, wavering = 0, belowRout = 0;
            bool decisive = impact.SevereWoundsCleared >= FieldAidWoundsForDecisiveCast;
            foreach (BattleAbilityTarget target in impact.Targets)
            {
                switch (target.Effect)
                {
                    case BattleAbilityEffect.Strike: soldiers += target.Soldiers; break;
                    case BattleAbilityEffect.Commander: commanders++; break;
                }
                if (target.Morale.Steadied)
                {
                    steadied++;
                    decisive = true;
                }
                if (target.Morale.CrossedWaveringLine)
                    wavering++;
                if (target.Morale.CrossedRoutLine)
                {
                    belowRout++;
                    Squad threatened = _squads[target.Subject];
                    decisive |= threatened.BoundTicks == 0 && threatened.Encirclement != Encirclement.Trapped;
                }
            }
            int effective = formations > 0 || soldiers > 0 || commanders > 0 || impact.RecoveredStamina ? 1 : 0;
            var result = new BattleTechniqueTally(1, effective, formations, soldiers, commanders, impact.RestoredHealth,
                impact.SoldiersTreated, steadied, wavering, belowRout, decisive ? 1 : 0, impact.SevereWoundsCleared);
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

        bool hasChargeMitigation = records.Any(record => record.Tally.ChargeHitsWeakened > 0);
        bool hasTriage = hasChargeMitigation || records.Any(record => record.Tally.SevereWoundsCleared > 0);
        bool hasMorale = hasTriage || records.Any(record => record.Tally.SteadiedFormations > 0
            || record.Tally.WaveringThresholdCrossings > 0 || record.Tally.RoutThresholdCrossings > 0);
        bool hasTreatments = hasMorale || records.Any(record => record.Tally.SoldiersTreated > 0);
        writer.WriteUInt32(hasChargeMitigation ? TechniqueChargeSnapshotTag : hasTriage ? TechniqueTriageSnapshotTag
            : hasMorale ? TechniqueMoraleSnapshotTag
            : hasTreatments ? TechniqueTreatmentSnapshotTag : TechniqueTallySnapshotTag);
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
            if (hasMorale)
            {
                writer.WriteInt32(tally.SteadiedFormations);
                writer.WriteInt32(tally.WaveringThresholdCrossings);
                writer.WriteInt32(tally.RoutThresholdCrossings);
                writer.WriteInt32(tally.DecisiveCasts);
            }
            if (hasTriage)
                writer.WriteInt32(tally.SevereWoundsCleared);
            if (hasChargeMitigation)
            {
                writer.WriteInt32(tally.ChargeHitsWeakened);
                writer.WriteInt32(tally.ChargeDamagePrevented);
            }
        }
    }

    private void ReadTechniqueTallies(SimReader reader, uint tag)
    {
        int count = reader.ReadInt32();
        if (count <= 0 || count > _generals.Length * General.MaxSkills)
            throw new InvalidDataException("Invalid battle technique tally count.");
        for (int i = 0; i < count; i++)
        {
            int general = reader.ReadInt32();
            int slot = reader.ReadInt32();
            var tally = new BattleTechniqueTally(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
                reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), tag != TechniqueTallySnapshotTag ? reader.ReadInt32() : 0);
            if (tag is TechniqueMoraleSnapshotTag or TechniqueTriageSnapshotTag or TechniqueChargeSnapshotTag)
            {
                tally = tally with { SteadiedFormations = reader.ReadInt32(), WaveringThresholdCrossings = reader.ReadInt32(),
                    RoutThresholdCrossings = reader.ReadInt32(), DecisiveCasts = reader.ReadInt32() };
            }
            if (tag is TechniqueTriageSnapshotTag or TechniqueChargeSnapshotTag)
                tally = tally with { SevereWoundsCleared = reader.ReadInt32() };
            if (tag == TechniqueChargeSnapshotTag)
                tally = tally with { ChargeHitsWeakened = reader.ReadInt32(), ChargeDamagePrevented = reader.ReadInt32() };
            if ((uint)general >= (uint)_generals.Length || (uint)slot >= (uint)_generals[general].Stats.Skills.Count
                || _generals[general].TechniqueTallyAt(slot).Casts > 0
                || tally.Casts <= 0 || tally.EffectiveCasts < 0 || tally.EffectiveCasts > tally.Casts
                || tally.FormationsAffected < 0 || tally.SoldiersHit < 0 || tally.CommandersHit < 0 || tally.HealthRestored < 0
                || tally.SoldiersTreated < 0 || tally.SoldiersTreated > tally.HealthRestored
                || tally.SteadiedFormations < 0 || tally.WaveringThresholdCrossings < 0 || tally.RoutThresholdCrossings < 0
                || (long)tally.SteadiedFormations + tally.WaveringThresholdCrossings + tally.RoutThresholdCrossings > tally.FormationsAffected
                || tally.DecisiveCasts < 0 || tally.DecisiveCasts > tally.EffectiveCasts
                || tally.SevereWoundsCleared < 0 || tally.SevereWoundsCleared > tally.SoldiersTreated
                || tally.ChargeHitsWeakened < 0 || tally.ChargeDamagePrevented < tally.ChargeHitsWeakened
                || (tally.ChargeHitsWeakened == 0 && tally.ChargeDamagePrevented != 0)
                || (tally.ChargeHitsWeakened > 0 && (tally.EffectiveCasts == 0
                    || _generals[general].Stats.Skills[slot].Kind != GeneralSkillKind.BreakCharge))
                || tally.DecisiveCasts > (long)tally.SteadiedFormations + tally.RoutThresholdCrossings
                    + tally.SevereWoundsCleared / FieldAidWoundsForDecisiveCast)
                throw new InvalidDataException("Invalid battle technique tally.");
            _generals[general].SetTechniqueTally(slot, tally);
        }
    }
}
