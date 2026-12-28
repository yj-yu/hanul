using System.Linq;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    // EventSeen can precede the next UI frame by several ticks. Keep the
    // receipt for the open conversation only. Saves use the normal turn log.
    private (int Tick, int Actor, int Person)? _askedToRide;
    private (int Tick, int Actor, int Person, bool Joined, string Words)? _invitation;

    internal (bool Joined, string Words)? InvitationAnswer(int tick, int actor, int person) =>
        _invitation is { } reply && reply.Tick == tick && reply.Actor == actor && reply.Person == person
            ? (reply.Joined, reply.Words) : null;

    private ActionExecution AskToRide(int actor, int person)
    {
        int tick = World.Tick;
        _askedToRide = (tick, actor, person);
        HireCompanion(person);
        if (Time.Running || !StepOnce(wait: false))
            return new(Loc.IsEnglish ? "You ask them to ride with you." : "동행을 청했다.", AlreadyNoted: true);
        return InvitationAnswer(tick, actor, person) is { } reply
            ? new($"“{reply.Words}”", AlreadyNoted: true)
            : new(Loc.T("지금은 할 수 없다"), Blocked: true);
    }

    private void RecordCompanionAnswer(CampaignEvent e)
    {
        if (e.Kind is not (CampaignEventKind.CompanionJoined or CampaignEventKind.CompanionRefused)
            // JoinForNothing also emits CompanionJoined, with no request from us.
            || _askedToRide != (e.Tick, e.CharacterB, e.CharacterA)
            || e.CharacterB != HeroId || World.CharacterById(e.CharacterA) is not { } person) return;

        _askedToRide = null;
        bool joined = e.Kind == CampaignEventKind.CompanionJoined;
        string words = (joined, person.BestAbility(), Loc.IsEnglish) switch
        {
            (true, Ability.Valour, true) => "My blade goes with you. Lead on.",
            (true, Ability.Valour, false) => "내 칼도 함께 가겠소. 앞장서시오.",
            (false, Ability.Valour, true) => "Keep your silver. My blade stays here.",
            (false, Ability.Valour, false) => "은은 거두시오. 내 칼은 여기 남겠소.",
            (true, Ability.Wisdom, true) => "I'll read the road. You set the pace.",
            (true, Ability.Wisdom, false) => "길은 내가 살피지요. 먼저 걸으세요.",
            (true, _, true) => "Let's go. I'll be right behind you.",
            (true, _, false) => "같이 갑시다. 바로 뒤따를게요.",
            (false, _, true) => "I have ties here. Go on without me.",
            _ => "아직 이곳에 마음이 남아 있어요. 먼저 가세요.",
        };
        _invitation = (e.Tick, e.CharacterB, person.Id, joined, words);
        RememberConversation(e.CharacterB, person.Id, PersonName(person.Id),
            Loc.IsEnglish ? "Ride with me?" : "함께 가겠소?", words);
    }

    internal string? CompanyGreeting(Character actor, Character person)
    {
        var receipt = actor.Id == HeroId ? DayPay(person.Id) : null;
        if (actor.Id == HeroId && AfterBattleGreeting(person, receipt?.Tick ?? -1) is { } greeting)
            return greeting;
        if (receipt is { } pay)
        {
            if (pay.Left)
                return Loc.IsEnglish ? "“You couldn't pay me. I'll look for work here.”" : "“품삯도 못 받았는데 더 갈 순 없소. 여기서 일거리를 찾겠소.”";
            if (!pay.Paid)
                return Loc.IsEnglish ? "“I can go a day without pay. Have it ready tomorrow.”" : "“오늘은 빈손으로도 같이 가겠소. 내일은 품삯을 마련해 주시오.”";
            return Loc.IsEnglish
                ? $"“Got my {pay.Wage} silver. Which road are we taking?”"
                : $"“품삯 {pay.Wage}푼 잘 받았소. 어느 길로 갈까요?”";
        }
        var last = ConversationsWith(actor.Id, person.Id).FirstOrDefault();
        if (last.Question is not ("함께 가겠소?" or "Ride with me?")) return null;
        if (person.Post == CharacterPost.Companion && person.Follows == actor.Id)
            return Loc.IsEnglish ? "“I'm with you. Which road do we take?”" : "“같이 가기로 했잖소. 어느 길로 갈까요?”";
        if (person.Post != CharacterPost.Drifter || person.LastApproach != last.Tick / CampaignWorld.TicksPerDay
            || World.Day - person.LastApproach >= CampaignWorld.RefusalDays) return null;
        return Loc.IsEnglish ? "“I meant it. Give me some time.”" : "“내 대답은 그대로요. 생각할 시간을 좀 주시오.”";
    }
}
