using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public readonly record struct CompanyWageBudget(int Companions, int Due, int Purse, CompanionWageBudget? Selected);
public readonly record struct CompanionWageBudget(int Due, bool Covered);

public sealed partial class CampaignWorld
{
    /// <summary>A cash-on-hand estimate which holds the current company and wage rates fixed.</summary>
    public CompanyWageBudget CompanyWageBudgetOf(Character leader, int selected = -1)
    {
        ArgumentNullException.ThrowIfNull(leader);

        int remaining = leader.Silver;
        int rate = WageOf(leader);
        int count = 0;
        int total = 0;
        CompanionWageBudget? chosen = null;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive || person.Post != CharacterPost.Companion || person.Follows != leader.Id)
            {
                continue;
            }

            count++;
            int due = DrawsCompanionWage(person, leader) ? WageFromRate(person, rate) : 0;
            total += due;
            bool covered = due == 0 || remaining >= due;
            if (covered)
            {
                remaining -= due;
            }

            if (person.Id == selected)
            {
                chosen = new CompanionWageBudget(due, covered);
            }
        }

        return new CompanyWageBudget(count, total, leader.Silver, chosen);
    }

    private static bool DrawsCompanionWage(Character person, Character leader) =>
        person.Spouse != leader.Id && !person.IsSwornTo(leader.Id);
}
