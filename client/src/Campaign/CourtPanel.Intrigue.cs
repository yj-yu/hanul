using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The intrigue page: court events to answer, factions, plots, secrets, hooks and claims, and the house's legacies.</summary>
public partial class CourtPanel
{
    private static (string Title, int X)[] IntrigueColumns => new[]
    {
        (Loc.T("구분"), 10), (Loc.T("내용"), 70), (Loc.T("대상"), 236), (Loc.T("진척, 세기"), 360), (Loc.T("비고"), 452),
    };

    private enum IntrigueRowKind
    {
        CourtEvent,
        Faction,
        Scheme,
        Secret,
        Hook,
        Claim,
    }

    private readonly record struct IntrigueRow(IntrigueRowKind Kind, int Id, string[] Cells);

    private readonly List<IntrigueRow> _intrigue = new();

    /// <summary>The person last picked on the court or prisoner pages: the target of a plot started here.</summary>
    private int _mark = -1;

    private void CollectIntrigue(CampaignWorld world, int f)
    {
        _intrigue.Clear();
        Character? me = _run!.Schemer;
        int meId = me?.Id ?? -1;
        foreach (PendingCourtEvent pending in world.PendingCourtEvents)
        {
            if (pending.Subject == meId || (_run.RulesCourt && pending.Court == f && !world.IsHero(pending.Subject)))
            {
                CourtEventDef def = world.Content.GetCourtEvent(pending.EventId);
                HouseMediatorOffer? mediator = _run.EventMediator(pending, def);
                int options = def.Options.Count(option => mediator is not null || !CampaignRun.IsMediationOption(option));
                _intrigue.Add(new IntrigueRow(IntrigueRowKind.CourtEvent, pending.Id, new[]
                {
                    def.Dilemma ? Loc.T("군주의 고민") : Loc.T("궁정 사건"), Trim(def.Names.Local(), 16), Trim(_run.PersonName(pending.Subject), 12), Loc.F("{0}일 남음", Math.Max(0, pending.ExpiresDay - world.Day)), Loc.F("1~{0} 선택", options),
                }));
            }
        }

        foreach (CourtFaction faction in world.CourtFactions)
        {
            if (faction.Court != f)
            {
                continue;
            }

            string goal = faction.Claimant >= 0 ? Loc.F("{0} 옹립", Trim(_run.PersonName(faction.Claimant), 10)) : Loc.T("왕권 견제");
            _intrigue.Add(new IntrigueRow(IntrigueRowKind.Faction, faction.Id, new[]
            {
                IntrigueText.Faction(faction.Kind), Loc.F("{0} 외 {1}명", Trim(_run.PersonName(faction.Leader), 10), faction.Members.Count - 1), goal,
                Loc.F("세력 {0}%, 불만 {1}", world.FactionPowerPercent(faction), faction.Discontent), faction.DemandDay >= 0 ? Loc.T("요구 중 Y/N") : "—",
            }));
        }

        foreach (Scheme scheme in world.Schemes)
        {
            if (scheme.Owner != meId)
            {
                continue;
            }

            _intrigue.Add(new IntrigueRow(IntrigueRowKind.Scheme, scheme.Id, new[]
            {
                Loc.T("음모"), IntrigueText.Scheme(scheme.Kind), Trim(SchemeTarget(scheme), 16), Loc.F("{0}%, 성공 {1}%", scheme.Progress, world.SchemeOdds(scheme)),
                Loc.F("발각 {0:0.#}%/일", world.SchemeDiscovery(scheme) / 10.0),
            }));
        }

        foreach (Secret secret in world.Secrets)
        {
            if (!secret.Knows(meId))
            {
                continue;
            }

            bool mine = secret.Owner == meId;
            _intrigue.Add(new IntrigueRow(IntrigueRowKind.Secret, secret.Id, new[]
            {
                mine ? Loc.T("내 비밀") : Loc.T("비밀"), IntrigueText.Secret(secret.Kind), Trim(_run.PersonName(secret.Owner), 12), Loc.F("아는 이 {0}명", secret.KnownBy.Count), mine ? Loc.T("숨겨야 한다") : Loc.T("R 폭로"),
            }));
        }

        foreach (Hook hook in world.Hooks)
        {
            if (hook.Holder != meId && hook.Target != meId)
            {
                continue;
            }

            bool held = hook.Holder == meId;
            int ready = hook.ReadyDay - world.Day;
            _intrigue.Add(new IntrigueRow(IntrigueRowKind.Hook, hook.Holder * 100000 + hook.Target, new[]
            {
                held ? Loc.T("약점 쥠") : Loc.T("약점 잡힘"), hook.Strong ? Loc.T("강한 약점") : Loc.T("약한 약점"), Trim(_run.PersonName(held ? hook.Target : hook.Holder), 12),
                ready > 0 ? Loc.F("{0}일 뒤", ready) : Loc.T("지금"), held ? Loc.T("L 충성, S 은, J 출사") : "—",
            }));
        }

        for (int i = 0; i < world.Claims.Count; i++)
        {
            Claim claim = world.Claims[i];
            bool ours = claim.Kind is ClaimKind.Ancestral or ClaimKind.Holy ? claim.Court == f : claim.Holder == meId || world.CharacterById(claim.Holder)?.Faction == f;
            if (!ours)
            {
                continue;
            }

            string what = claim.Region >= 0 ? _run.RegionName(claim.Region) : Loc.F("{0} 옥좌", _run.FactionName(claim.Court));
            string holder = claim.Holder >= 0 ? _run.PersonName(claim.Holder) : _run.FactionName(claim.Court);
            bool pressable = claim.Region >= 0 && world.PressableClaim(f, claim.Region) is not null;
            _intrigue.Add(new IntrigueRow(IntrigueRowKind.Claim, i, new[]
            {
                Loc.T("명분"), IntrigueText.Claim(claim.Kind), Trim(what, 16), Trim(holder, 12), pressable && _run.RulesCourt ? Loc.T("P 명분 전쟁") : "—",
            }));
        }
    }

    private string SchemeTarget(Scheme scheme) => scheme.Kind switch
    {
        SchemeKind.Network => _run!.FactionName(scheme.Target) + Loc.T(" 궁정"),
        SchemeKind.Fabricate => _run!.RegionName(scheme.Region),
        _ => _run!.PersonName(scheme.Target),
    };

    private string IntrigueTitle(CampaignWorld world, int f)
    {
        Character? me = _run!.Schemer;
        Character? spy = world.SpymasterOf(f);
        string stress = me is null ? string.Empty : Loc.F(", 스트레스 {0}({1})", me.Stress, IntrigueText.StressBand(me.Stress));
        House? house = me is null ? null : world.HouseOf(me);
        string renown = house is null ? string.Empty : Loc.F(", 위업 {0}", house.Renown);
        return Loc.F("{0} 음모, 첩보 담당 {1}{2}{3}", _run.FactionName(f), (spy is null ? Loc.T("없음") : spy.Shown()), stress, renown);
    }

    private void DescribeIntrigue(CampaignWorld world, int f)
    {
        RemovePortrait();
        var text = new StringBuilder();
        Character? mark = world.CharacterById(_mark);
        if (_selected >= 0 && _selected < _intrigue.Count)
        {
            IntrigueRow row = _intrigue[_selected];
            switch (row.Kind)
            {
                case IntrigueRowKind.CourtEvent when world.PendingCourtEventById(row.Id) is { } pending:
                {
                    CourtEventDef def = world.Content.GetCourtEvent(pending.EventId);
                    HouseMediatorOffer? mediator = _run!.EventMediator(pending, def);
                    text.Append(_run.CourtEventText(pending)).Append('\n');
                    for (int o = 0; o < def.Options.Count; o++)
                    {
                        CourtEventOption option = def.Options[o];
                        if (mediator is not null || !CampaignRun.IsMediationOption(option))
                            text.Append(o + 1).Append(") ").Append(_run.CourtOptionName(option, mediator)).Append("   ");
                    }

                    break;
                }

                case IntrigueRowKind.Faction when world.CourtFactionById(row.Id) is { } faction:
                    text.Append(IntrigueText.Faction(faction.Kind)).Append(": ");
                    foreach (int member in faction.Members)
                    {
                        text.Append(_run!.PersonName(member)).Append(' ');
                    }

                    text.Append('\n').Append(faction.Kind == CourtFactionKind.Claimant
                        ? Loc.T("요구를 받아들이면 군주가 물러나고 옹립된 이가 오른다. 물리치면 들고일어나며, 세력이 클수록 이길 공산이 크다.")
                        : Loc.T("요구를 받아들이면 국고의 절반을 나눠 주고 가문의 명망이 깎인다. 물리치면 들고일어나며, 지면 우두머리는 쫓겨나고 나머지의 약점을 쥔다."));
                    break;

                case IntrigueRowKind.Scheme when world.SchemeById(row.Id) is { } scheme:
                    text.Append(IntrigueText.Scheme(scheme.Kind)).Append(" → ").Append(SchemeTarget(scheme))
                        .Append(Loc.T(", 힘 ")).Append(world.SchemePower(scheme)).Append(Loc.T(" 대 저항 ")).Append(world.SchemeResistance(scheme))
                        .Append(Loc.T(", 협력자 ")).Append(world.SchemeAgents(scheme)).Append(Loc.T("명, X 그만두기"));
                    break;

                case IntrigueRowKind.Secret when world.SecretById(row.Id) is { } secret:
                    text.Append(_run!.PersonName(secret.Owner)).Append(Loc.T("의 ")).Append(IntrigueText.Secret(secret.Kind)).Append(", ")
                        .Append(world.Day - secret.Day).Append(Loc.T("일 전의 일, 폭로하면 명성을 잃고, 살인은 피해자 가문이 원수가 된다"));
                    break;

                case IntrigueRowKind.Claim:
                    text.Append(Loc.T("명분이 있는 땅을 치면 세상의 비난이 덜하고, 그 땅을 빼앗는 순간 전쟁이 끝난다. 신하의 명분이면 그 땅이 그의 봉토가 된다."));
                    break;

                default:
                    text.Append(Loc.T("약점은 한 번 쓰면 사라지고, 살인이나 반역 같은 강한 약점은 한 해 뒤에 다시 쓸 수 있다."));
                    break;
            }
        }
        else
        {
            text.Append(Loc.T("아직 꾸미는 일도, 쥔 약점도 없다. 첩보 담당을 세우면 궁정과 첩보망이 닿는 궁정의 비밀이 드러난다."));
        }

        text.Append('\n').Append(Loc.T("표적: ")).Append(mark is null ? Loc.T("궁정, 포로 쪽에서 사람을 고르면 표적이 된다") : $"{mark.Shown()} ({PeopleText.Post(mark.Post)})");
        House? house = _run!.Schemer is { } me ? world.HouseOf(me) : null;
        if (house is not null)
        {
            text.Append(Loc.T(", 유산 "));
            for (int t = 0; t < House.LegacyTracks; t++)
            {
                var track = (LegacyTrack)t;
                text.Append(IntrigueText.Legacy(track)).Append(house.Legacy(track)).Append(t + 1 < House.LegacyTracks ? ", " : string.Empty);
            }
        }

        _detail!.Text = text.ToString();
    }

    private bool HandleIntrigueKey(InputEventKey key, CampaignWorld world, int f, int hoverRegion)
    {
        Character? me = _run!.Schemer;
        if (me is null)
        {
            Notice(Loc.T("음모를 꾸밀 사람이 없다"));
            return true;
        }

        IntrigueRow? row = _selected >= 0 && _selected < _intrigue.Count ? _intrigue[_selected] : null;
        Character? mark = world.CharacterById(_mark);
        if (key.ShiftPressed && key.Keycode is >= Key.Key1 and <= Key.Key5)
        {
            House? house = world.HouseOf(me);
            var track = (LegacyTrack)(key.Keycode - Key.Key1);
            if (house is null || house.Head != me.Id)
            {
                Notice(Loc.T("가주만이 유산을 세운다"));
            }
            else if (house.Legacy(track) >= House.MaxLegacy || house.Renown < house.LegacyCost(track))
            {
                Notice(Loc.F("{0}: 위업 {1}이 든다 (지금 {2})", IntrigueText.Legacy(track), house.LegacyCost(track), house.Renown));
            }
            else
            {
                _run.UnlockLegacy(house.Id, track);
                Notice(Loc.F("{0} 유산, {1}", IntrigueText.Legacy(track), IntrigueText.LegacyRule(track)));
                GameAudio.Play("bookOpen", -8f, 100);
            }

            return true;
        }

        switch (key.Keycode)
        {
            case >= Key.Key1 and <= Key.Key5 when row is { Kind: IntrigueRowKind.CourtEvent }
                && world.PendingCourtEventById(row.Value.Id) is { } meeting:
                int index = (int)(key.Keycode - Key.Key1);
                CourtEventDef def = world.Content.GetCourtEvent(meeting.EventId);
                if (index < def.Options.Count)
                {
                    bool mediation = CampaignRun.IsMediationOption(def.Options[index]);
                    HouseMediatorOffer? mediator = mediation ? _run.EventMediator(meeting, def) : null;
                    if (!mediation || mediator is not null)
                    {
                        _run.ChooseCourtEvent(meeting.Id, index, mediator?.Person.Id ?? -1);
                        GameAudio.Play("bookFlip1", -8f, 100);
                    }
                }
                return true;
            case Key.Y or Key.N when row is { Kind: IntrigueRowKind.Faction } && _run.RulesCourt:
                _run.AnswerFaction(row.Value.Id, key.Keycode == Key.Y);
                Notice(key.Keycode == Key.Y ? Loc.T("요구를 받아들였다") : Loc.T("요구를 물리쳤다, 칼이 뽑힌다"));
                return true;
            case Key.X when row is { Kind: IntrigueRowKind.Scheme }:
                _run.AbandonScheme(row.Value.Id);
                Notice(Loc.T("음모를 거두었다"));
                return true;
            case Key.R when row is { Kind: IntrigueRowKind.Secret }:
                _run.ExposeSecret(me.Id, row.Value.Id);
                Notice(Loc.T("비밀을 세상에 퍼뜨렸다"));
                return true;
            case Key.L or Key.S or Key.J when row is { Kind: IntrigueRowKind.Hook } && row.Value.Id / 100000 == me.Id:
            {
                HookDemand demand = key.Keycode == Key.L ? HookDemand.Loyalty : key.Keycode == Key.S ? HookDemand.Silver : HookDemand.Service;
                int target = row.Value.Id % 100000;
                Hook? hook = world.HookOn(me.Id, target);
                string? why = hook is null ? "gone" : world.HookObstacle(hook, demand);
                if (why is null)
                {
                    _run.UseHook(me.Id, target, demand);
                    Notice($"{_run.PersonName(target)}: {IntrigueText.Demand(demand)}");
                }
                else
                {
                    Notice(why switch { "cooldown" => Loc.T("아직 다시 쓸 수 없다"), "court" => Loc.T("그 요구는 이 사람에게 통하지 않는다"), "poor" => Loc.T("털어 갈 은이 없다"), _ => Loc.T("쓸 수 없는 약점이다") });
                }

                return true;
            }

            case Key.P when row is { Kind: IntrigueRowKind.Claim } && _run.RulesCourt:
            {
                Claim claim = world.Claims[row.Value.Id];
                if (claim.Region >= 0 && world.PressableClaim(f, claim.Region) is not null)
                {
                    _run.PressClaim(claim.Region);
                    Notice(Loc.F("{0}의 명분을 내세워 군을 일으킨다", _run.RegionName(claim.Region)));
                }

                return true;
            }

            case Key.M or Key.U or Key.H:
            {
                SchemeKind kind = key.Keycode == Key.M ? SchemeKind.Murder : key.Keycode == Key.U ? SchemeKind.Seduce : SchemeKind.Sway;
                if (mark is null)
                {
                    Notice(Loc.T("먼저 궁정이나 포로 쪽에서 표적을 고른다"));
                    return true;
                }

                Begin(world, me, kind, mark.Id, -1, mark.Shown());
                return true;
            }

            case Key.F:
                if (hoverRegion < 0)
                {
                    Notice(Loc.T("명분을 지어낼 땅 위에 마우스를 올린다"));
                    return true;
                }

                Begin(world, me, SchemeKind.Fabricate, -1, hoverRegion, _run.RegionName(hoverRegion));
                return true;
            case Key.K:
            {
                int court = hoverRegion >= 0 ? world.Regions[hoverRegion].Owner : -1;
                if (court < 0)
                {
                    Notice(Loc.T("첩보망을 펼 궁정의 땅 위에 마우스를 올린다"));
                    return true;
                }

                Begin(world, me, SchemeKind.Network, court, -1, _run.FactionName(court) + Loc.T(" 궁정"));
                return true;
            }

            case Key.Z when _run.RulesCourt:
                if (mark is null || mark.Faction != f)
                {
                    Notice(Loc.T("궁정 쪽에서 내 신하를 골라 첩보 담당으로 세운다"));
                    return true;
                }

                _run.AppointSpymaster(mark.Id);
                Notice(Loc.F("{0} 첩보 담당으로 세웠다", PeopleText.Object(mark.Shown())));
                return true;
            default:
                return key.Keycode is >= Key.A and <= Key.Z or >= Key.Key0 and <= Key.Key9;
        }
    }

    private void Begin(CampaignWorld world, Character me, SchemeKind kind, int target, int region, string label)
    {
        string? why = world.SchemeObstacle(me, kind, target, region);
        if (why is null)
        {
            _run!.StartScheme(me.Id, kind, target, region);
            Notice(Loc.F("{0}: {1}을(를) 꾸미기 시작한다", label, IntrigueText.Scheme(kind)));
            GameAudio.Play("bookOpen", -8f, 100);
            return;
        }

        Notice(why switch
        {
            "busy" => Loc.F("음모는 한 번에 {0}개까지", CampaignWorld.MaxSchemesPerPerson),
            "already" => Loc.T("이미 꾸미는 일이다"),
            "unable" => Loc.T("지금은 음모를 꾸밀 수 없다"),
            _ => Loc.T("그 표적에는 그 음모가 통하지 않는다"),
        });
    }
}
