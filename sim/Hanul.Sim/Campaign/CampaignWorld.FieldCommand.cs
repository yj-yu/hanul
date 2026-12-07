using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

/// <summary>The evidence a court weighs when it fills a field command.</summary>
public readonly record struct FieldCommandAssessment(int Ability, int Service, int LocalExperience, int Comrades, int Trust)
{
    public int Total => Ability + Service + LocalExperience + Comrades + Trust;
}

public sealed partial class CampaignWorld
{
    private const int FieldExperienceDays = 60;

    /// <summary>Estimate how well a candidate fits this army using their record and relationships.</summary>
    public FieldCommandAssessment AssessFieldCommand(Army army, Character candidate)
    {
        ArgumentNullException.ThrowIfNull(army);
        ArgumentNullException.ThrowIfNull(candidate);

        int ability = candidate.Valour + candidate.Command;
        int service = Math.Clamp(candidate.Battles, 0, 6) + Math.Clamp(candidate.Victories, 0, 4) * 2;
        int localExperience = 0;
        int comrades = OfficerArmyOf(candidate)?.Id == army.Id ? 10 : 0;

        if (SoulOf(candidate.Id) is { } soul)
        {
            for (int i = soul.Memories.Count - 1; i >= 0; i--)
            {
                Memory memory = soul.Memories[i];
                if (Day - memory.Day > FieldExperienceDays)
                {
                    break;
                }

                if (memory.Kind != MemoryKind.FoughtBeside)
                {
                    continue;
                }

                if (localExperience == 0 && Hops(army.Node, memory.Region) <= 1)
                {
                    localExperience = 8;
                }

                if (comrades == 0 && CharacterById(memory.Other) is { IsAlive: true } comrade
                    && OfficerArmyOf(comrade)?.Id == army.Id && candidate.RelationWith(comrade.Id) >= 20
                    && comrade.RelationWith(candidate.Id) >= 20)
                {
                    comrades = 10;
                }

                if (localExperience != 0 && comrades != 0)
                {
                    break;
                }
            }
        }

        int trust = (candidate.Loyalty - 50) / 10;
        if (RulerOf(army.Faction) is { } ruler && ruler.Id != candidate.Id)
        {
            trust += candidate.RelationWith(ruler.Id) / 20;
        }

        return new FieldCommandAssessment(ability, service, localExperience, comrades, Math.Clamp(trust, -10, 10));
    }
}
