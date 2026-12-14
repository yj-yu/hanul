using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Shared.Presentation;

/// <summary>The precise pending event and authority advertised by a Next Up row, independent of later queue order.</summary>
public readonly record struct NextUpCourtEvent(int Actor, int Player, int ViewFaction, bool RulesCourt,
    int PendingId, ContentId EventId, int Subject, int Other, int Court, int StartedDay, int ExpiresDay)
{
    public static NextUpCourtEvent? Resolve(PendingCourtEvent? pending, int actor, int player, int viewFaction,
        bool rulesCourt, int day, bool subjectAlive, bool subjectIsHero, bool subjectIsRuler, bool knownEvent)
    {
        if (pending is null || actor < 0 || pending.Id < 0 || pending.Subject < 0
            || !subjectAlive || !knownEvent || day >= pending.ExpiresDay)
        {
            return null;
        }

        // Match the existing intrigue visibility AND the command's actual authority.
        bool visible = pending.Subject == actor || (rulesCourt && viewFaction >= 0
            && pending.Court == viewFaction && !subjectIsHero);
        bool allowed = CampaignWorld.HeroOf(player) == pending.Subject
            || (player >= 0 && player == pending.Court && (!subjectIsHero || subjectIsRuler));
        if (!visible || !allowed)
            return null;

        return new NextUpCourtEvent(actor, player, viewFaction, rulesCourt, pending.Id, pending.EventId,
            pending.Subject, pending.Other, pending.Court, pending.Day, pending.ExpiresDay);
    }

    public bool Matches(NextUpCourtEvent? current) => current == this;

    public string Identity => $"court-event:{Actor}:{Player}:{ViewFaction}:{RulesCourt}:{PendingId}:{EventId}:{Subject}:{Other}:{Court}:{StartedDay}:{ExpiresDay}";
}
