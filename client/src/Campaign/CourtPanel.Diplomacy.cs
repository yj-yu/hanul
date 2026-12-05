using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CourtPanel
{
    private const int DiplomaticGift = 100;
    private const int PeaceGiftLimit = 200;
    private static readonly Key[] DiplomaticOrderKeys = { Key.P, Key.R, Key.L, Key.A, Key.G, Key.B, Key.D };
    private DiplomacyTarget? _diplomacyActionTarget;
    private int _lastDiplomacyTick = -1;

    private readonly record struct DiplomacyTarget(CampaignRun Run, int Receiver, int Other, int? OfferId);

    private DiplomacyTarget? ReadDiplomacyTarget(CampaignWorld world, int receiver)
    {
        if (_run is not { RulesCourt: true, AwaitingBattle: null } run || receiver < 0 || _selected < 0 || _selected >= _courts.Count)
        {
            return null;
        }

        int other = _courts[_selected];
        return new DiplomacyTarget(run, receiver, other, OfferToAnswer(world, receiver, other)?.Id);
    }

    private string DiplomaticActions(CampaignWorld world, DiplomacyTarget? target)
    {
        if (target is not { } current || _lastDiplomacyTick == world.Tick)
        {
            return string.Empty;
        }

        var actions = new List<string>();
        if (current.OfferId is int offerId && world.OfferById(offerId) is { } offer)
        {
            if (world.CanAcceptDiplomaticOffer(offer))
            {
                actions.Add("Y " + Loc.T("제안 수락"));
            }
            actions.Add("N " + Loc.T("제안 거절"));
        }

        foreach (Key key in DiplomaticOrderKeys)
        {
            if (!MaySendDiplomaticAction(world, current, key))
            {
                continue;
            }

            DiplomaticAction action = ActionFor(key)!.Value;
            string label = key switch
            {
                Key.P => Loc.T("화친 청하기"),
                Key.A => Loc.T("동맹 청하기"),
                Key.G => Loc.F("은 {0} 선물", DiplomaticGift),
                _ => PeopleText.ActionName(action),
            };
            actions.Add($"{key} {label}");
            if (key == Key.P && world.Factions[current.Receiver].Silver > 0)
            {
                int silver = Math.Min(PeaceGiftLimit, world.Factions[current.Receiver].Silver);
                actions.Add("Shift+P " + Loc.F("은 {0}을 얹어 화친 청하기", silver));
            }
        }

        return string.Join(PanelChrome.ActionSeparator, actions);
    }

    private static DiplomaticAction? ActionFor(Key key) => key switch
    {
        Key.P => DiplomaticAction.OfferPeace,
        Key.R => DiplomaticAction.DemandTribute,
        Key.L => DiplomaticAction.DemandCession,
        Key.A => DiplomaticAction.ProposeAlliance,
        Key.G => DiplomaticAction.SendGift,
        Key.B => DiplomaticAction.BreakAlliance,
        Key.D => DiplomaticAction.DeclareWar,
        _ => null,
    };

    private static bool MaySendDiplomaticAction(CampaignWorld world, DiplomacyTarget target, Key key) =>
        ActionFor(key) is { } action && world.CanSendDiplomaticAction(target.Receiver, target.Other, action)
        && (key != Key.G || world.Factions[target.Receiver].Silver >= DiplomaticGift);

    private void RunDiplomacyButton(DiplomacyTarget rendered, Key key, bool shift)
    {
        if (!Visible || _page != Page.Diplomacy || _run != rendered.Run
            || ReadDiplomacyTarget(rendered.Run.World, rendered.Run.ViewFaction) != rendered)
        {
            return;
        }
        TryDiplomacyOrder(rendered, key, shift);
    }

    private bool HandleDiplomacyKey(InputEventKey key, CampaignWorld world, int faction)
    {
        if (key.Keycode is not (Key.Y or Key.N) && ActionFor(key.Keycode) is null)
        {
            return false;
        }
        if (ReadDiplomacyTarget(world, faction) is { } current)
        {
            TryDiplomacyOrder(current, key.Keycode, key.ShiftPressed);
        }
        return true;
    }

    private void TryDiplomacyOrder(DiplomacyTarget target, Key key, bool shift)
    {
        CampaignRun run = target.Run;
        CampaignWorld world = run.World;
        if (_lastDiplomacyTick == world.Tick)
        {
            return;
        }

        string other = run.FactionName(target.Other);
        string notice;
        if (key is Key.Y or Key.N)
        {
            bool accept = key == Key.Y;
            if (target.OfferId is not int id || world.OfferById(id) is not { } offer || offer.ExpiresDay <= world.Day)
            {
                Notice(Loc.F("{0}에서 온 제안이 없다", other));
                return;
            }
            if (accept && !world.CanAcceptDiplomaticOffer(offer))
            {
                Notice(OfferAcceptanceProblem(world, offer));
                return;
            }

            run.AnswerOffer(offer.Id, accept);
            notice = accept ? Loc.F("{0}의 {1} 제안을 받아들였다", other, PeopleText.ActionName(offer.Action))
                : Loc.F("{0}의 {1} 제안을 물리쳤다", other, PeopleText.ActionName(offer.Action));
        }
        else
        {
            if (!MaySendDiplomaticAction(world, target, key))
            {
                Notice(Loc.T("지금은 이 외교 명령을 내릴 수 없다."));
                return;
            }

            DiplomaticAction action = ActionFor(key)!.Value;
            int silver = key == Key.G ? DiplomaticGift
                : key == Key.P && shift ? Math.Min(PeaceGiftLimit, world.Factions[target.Receiver].Silver) : 0;
            run.Diplomacy(target.Other, action, silver);
            notice = action switch
            {
                DiplomaticAction.DeclareWar => Loc.F("{0}에 전쟁을 선포했다{1}", other,
                    world.Allied(target.Receiver, target.Other) ? Loc.T(", 동맹을 깨뜨렸다") : string.Empty),
                DiplomaticAction.OfferPeace => Loc.F("{0}에 화친을 청했다{1}, 사흘 안에 답이 온다", other,
                    silver > 0 ? Loc.F(", 은 {0}을 얹었다", silver) : string.Empty),
                DiplomaticAction.DemandTribute => Loc.F("{0}에 조공 은 {1}을 요구했다, 사흘 안에 답이 온다", other,
                    world.TributeAsked(target.Receiver, target.Other)),
                DiplomaticAction.DemandCession => Loc.F("{0}에 {1} 할양을 요구했다, 사흘 안에 답이 온다", other,
                    run.RegionName(world.WarGoalOf(target.Receiver, target.Other))),
                DiplomaticAction.ProposeAlliance => Loc.F("{0}에 동맹을 청했다, 호감이 높고 적을 함께 두어야 받아들인다", other),
                DiplomaticAction.BreakAlliance => Loc.F("{0}과의 동맹을 깨뜨렸다, 저쪽이 오래 기억할 것이다", other),
                _ => Loc.F("{0}에 은 100을 선물로 보냈다, 호감 +10", other),
            };
        }

        _lastDiplomacyTick = world.Tick;
        if (!run.Time.Running && !run.StepOnce(wait: false))
        {
            notice = Loc.T("외교 명령을 접수했다. 시간이 흐르면 처리된다.");
        }
        Notice(notice);
        GameAudio.UiConfirm();
        Refresh();
    }

    private static string OfferAcceptanceProblem(CampaignWorld world, DiplomaticOffer offer)
    {
        if (offer.Action is DiplomaticAction.Ransom or DiplomaticAction.DemandTribute
            && world.Factions[offer.To].Silver < offer.Silver)
        {
            return Loc.F("수락하려면 은 {0}이 더 필요하다.", offer.Silver - world.Factions[offer.To].Silver);
        }
        return Loc.T("상황이 바뀌어 이 제안을 받아들일 수 없다.");
    }
}
