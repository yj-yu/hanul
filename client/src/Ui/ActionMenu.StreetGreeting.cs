using System.Linq;
using Hanul.Client.Campaign;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Ui;

public partial class ActionMenu
{
    // Only the fallback after requests, reunions and stories have had their say.
    private string? StreetGreeting()
    {
        if (_run is not { } run || _context?.Person is not { } other
            || _personContact != CampaignRun.PersonContact.Town)
            return null;

        var actor = _context.Actor;
        var world = run.World;
        var introduction = _street?.SpokenIntroduction(other.Id);
        int opinion = world.OpinionOf(other, actor);
        int town = world.LocationOf(actor);
        bool sought = other.Post == CharacterPost.Drifter && run.NewsArrival?.News is { } heard
            && heard.Rumor.Other == other.Id && world.BondOf(other, actor) == BondKind.None
            && run.NewsTalentHere(heard, town)?.Id == other.Id;
        if (other.RelationWith(actor.Id) < 0 || opinion < 0 && (!sought || opinion <= -40))
            return introduction == null ? null : $"“{introduction}”";

        bool english = Loc.IsEnglish;
        // An interrupted exchange resumes with the actual speaker’s last words.
        var last = run.ConversationsWith(actor.Id, other.Id).FirstOrDefault();
        if (run.RecalledStreetNews(last) is { } recalled)
        {
            _said!.Text = english ? "Earlier · Ask for news" : "조금 전 · 소식 묻기";
            _said.Show();
            _recalledNews = true;
            return $"“{recalled}”";
        }
        if (introduction != null) return $"“{introduction}”";
        if (last.Answer is { Length: > 0 } answer && (world.Tick - last.Tick is >= 0 and < CampaignWorld.TicksPerHour
            || run.OngoingConversation(actor.Id) == other.Id)
            && english != answer.Any(c => c is >= '가' and <= '힣'))
        {
            _said!.Text = english ? $"Earlier · {last.Question}" : $"조금 전 · {last.Question}";
            _said.Show();
            return $"“{answer}”";
        }

        var bond = world.BondOf(other, actor);
        if (bond == BondKind.Spouse)
        {
            // A past defeat elsewhere, a change of command or a new battle
            // with the same army must not turn a visit into a homecoming.
            if (actor.Army >= 0 && world.ArmyById(actor.Army) is { IsAlive: true } army
                && army.General == actor.Id && army.Node == town
                && run.RecentBattleReviews.FirstOrDefault(r => r.Army == army.Id) is { WinningArmy: >= 0 } battle
                && battle.Commander == actor.Id && battle.WinningArmy != army.Id && battle.RetreatTo == town
                && world.Tick - battle.Tick is >= 0 and < CampaignWorld.TicksPerDay
                && !run.ConversationsWith(actor.Id, other.Id).Any(turn => turn.Tick >= battle.Tick))
                return english ? "“You lost a battle. Lift your head, love. Are you hurt?”"
                    : "“졌다고 고개 숙이지 말아요. 얼굴 좀 봐요, 다친 덴 없어요?”";

            if (world.DailyOf(actor.Id) is { Hunger: >= CampaignWorld.HungryHunger })
                return english ? "“When did you last eat, love? You look famished.”"
                    : "“당신, 끼니는 언제 챙겼어요? 배고파 보이는데.”";
            return english ? "“I want to hear about your day. How did it go?”"
                : "“당신 얘기부터 듣고 싶어요. 오늘은 어땠어요?”";
        }

        if (bond is BondKind.Friend or BondKind.Sworn or BondKind.Comrade)
            return english ? "“Just between us, what’s on your mind?”"
                : "“우리 사이에 못 할 말이 어디 있소. 털어놓아 보시오.”";

        if (bond == BondKind.None && other.Post == CharacterPost.Courtier
            && other.Faction >= 0 && world.RulerOf(other.Faction)?.Id == actor.Id)
        {
            if (world.HourOfDay is < 5 or >= 22)
                return english ? "“It’s late, my liege. What troubles you?”"
                    : "“주군, 밤이 깊었습니다. 무슨 걱정이 있으십니까?”";
            return english ? "“My liege, what would you like to hear from town?”"
                : "“주군, 마을에서 궁금하신 일이라도 있으십니까?”";
        }

        // Let a stranger speak for themselves before the first question.
        if (sought && run.NewsArrival?.News is { } tip && (last.Answer == null || last.Tick < tip.Rumor.Tick))
            return other.BestAbility() switch
            {
                Ability.Valour when opinion < 0 => english ? "“My sword? Tell me whose blood you want first.”"
                    : "“내 칼이 필요하오? 누구 피를 보려는지부터 말하시오.”",
                _ when opinion < 0 => english ? "“Who sent you looking for me?”"
                    : "“누가 날 찾아보라 했소?”",
                Ability.Valour => english ? "“You need a sword? Who needs protecting?”"
                    : "“칼 쓸 사람을 찾으셨소? 누구를 지켜야 하오?”",
                Ability.Wisdom => english ? "“Show me the road. There’s always another way in.”"
                    : "“길을 짚어 보시오. 달리 들어갈 수도 있을 테니.”",
                Ability.Command => english ? "“I bring my people home. Will you let me call a retreat?”"
                    : "“난 내 사람들을 살려 데려오오. 물러설 때도 내게 맡기겠소?”",
                Ability.Governance => english ? "“I count the grain first. How many mouths must it feed?”"
                    : "“난 양곡부터 헤아리오. 먹여 살릴 입이 몇이오?”",
                _ => english ? "“Before anyone draws steel, let me talk to them.”"
                    : "“칼 뽑기 전에 내가 먼저 말을 건네 보리다.”",
            };

        return null;
    }
}
