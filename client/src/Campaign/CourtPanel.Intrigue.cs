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
    private static readonly (string Title, int X)[] IntrigueColumns =
    {
        ("구분", 10), ("내용", 70), ("대상", 236), ("진척·세기", 360), ("비고", 452),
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
                _intrigue.Add(new IntrigueRow(IntrigueRowKind.CourtEvent, pending.Id, new[]
                {
                    "궁정 사건", Trim(def.Names.Ko, 16), Trim(_run.PersonName(pending.Subject), 12), $"{Math.Max(0, pending.ExpiresDay - world.Day)}일 남음", $"1~{def.Options.Count} 선택",
                }));
            }
        }

        foreach (CourtFaction faction in world.CourtFactions)
        {
            if (faction.Court != f)
            {
                continue;
            }

            string goal = faction.Claimant >= 0 ? $"{Trim(_run.PersonName(faction.Claimant), 10)} 옹립" : "왕권 견제";
            _intrigue.Add(new IntrigueRow(IntrigueRowKind.Faction, faction.Id, new[]
            {
                IntrigueText.Faction(faction.Kind), $"{Trim(_run.PersonName(faction.Leader), 10)} 외 {faction.Members.Count - 1}명", goal,
                $"세력 {world.FactionPowerPercent(faction)}% · 불만 {faction.Discontent}", faction.DemandDay >= 0 ? "요구 중 Y/N" : "—",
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
                "음모", IntrigueText.Scheme(scheme.Kind), Trim(SchemeTarget(scheme), 16), $"{scheme.Progress}% · 성공 {world.SchemeOdds(scheme)}%",
                $"발각 {world.SchemeDiscovery(scheme) / 10.0:0.#}%/일",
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
                mine ? "내 비밀" : "비밀", IntrigueText.Secret(secret.Kind), Trim(_run.PersonName(secret.Owner), 12), $"아는 이 {secret.KnownBy.Count}명", mine ? "숨겨야 한다" : "R 폭로",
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
                held ? "약점 쥠" : "약점 잡힘", hook.Strong ? "강한 약점" : "약한 약점", Trim(_run.PersonName(held ? hook.Target : hook.Holder), 12),
                ready > 0 ? $"{ready}일 뒤" : "지금", held ? "L 충성 · S 은 · J 출사" : "—",
            }));
        }

        for (int i = 0; i < world.Claims.Count; i++)
        {
            Claim claim = world.Claims[i];
            bool ours = claim.Kind == ClaimKind.Ancestral ? claim.Court == f : claim.Holder == meId || world.CharacterById(claim.Holder)?.Faction == f;
            if (!ours)
            {
                continue;
            }

            string what = claim.Region >= 0 ? _run.RegionName(claim.Region) : $"{_run.FactionName(claim.Court)} 옥좌";
            string holder = claim.Holder >= 0 ? _run.PersonName(claim.Holder) : _run.FactionName(claim.Court);
            bool pressable = claim.Region >= 0 && world.PressableClaim(f, claim.Region) is not null;
            _intrigue.Add(new IntrigueRow(IntrigueRowKind.Claim, i, new[]
            {
                "명분", IntrigueText.Claim(claim.Kind), Trim(what, 16), Trim(holder, 12), pressable && _run.RulesCourt ? "P 명분 전쟁" : "—",
            }));
        }
    }

    private string SchemeTarget(Scheme scheme) => scheme.Kind switch
    {
        SchemeKind.Network => _run!.FactionName(scheme.Target) + " 궁정",
        SchemeKind.Fabricate => _run!.RegionName(scheme.Region),
        _ => _run!.PersonName(scheme.Target),
    };

    private string IntrigueTitle(CampaignWorld world, int f)
    {
        Character? me = _run!.Schemer;
        Character? spy = world.SpymasterOf(f);
        string stress = me is null ? string.Empty : $" · 스트레스 {me.Stress}({IntrigueText.StressBand(me.Stress)})";
        House? house = me is null ? null : world.HouseOf(me);
        string renown = house is null ? string.Empty : $" · 위업 {house.Renown}";
        return $"{_run.FactionName(f)} 음모 · 첩보 담당 {(spy is null ? "없음" : spy.Name)}{stress}{renown}";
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
                    text.Append(_run!.CourtEventText(pending)).Append('\n');
                    for (int o = 0; o < def.Options.Count; o++)
                    {
                        text.Append(o + 1).Append(") ").Append(def.Options[o].Names.Ko).Append(o + 1 < def.Options.Count ? "   " : string.Empty);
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
                        ? "요구를 받아들이면 군주가 물러나고 옹립된 이가 오른다. 물리치면 들고일어나며, 세력이 클수록 이길 공산이 크다."
                        : "요구를 받아들이면 국고의 절반을 나눠 주고 가문의 명망이 깎인다. 물리치면 들고일어나며, 지면 우두머리는 쫓겨나고 나머지의 약점을 쥔다.");
                    break;

                case IntrigueRowKind.Scheme when world.SchemeById(row.Id) is { } scheme:
                    text.Append(IntrigueText.Scheme(scheme.Kind)).Append(" → ").Append(SchemeTarget(scheme))
                        .Append(" · 힘 ").Append(world.SchemePower(scheme)).Append(" 대 저항 ").Append(world.SchemeResistance(scheme))
                        .Append(" · 협력자 ").Append(world.SchemeAgents(scheme)).Append("명 · X 그만두기");
                    break;

                case IntrigueRowKind.Secret when world.SecretById(row.Id) is { } secret:
                    text.Append(_run!.PersonName(secret.Owner)).Append("의 ").Append(IntrigueText.Secret(secret.Kind)).Append(" · ")
                        .Append(world.Day - secret.Day).Append("일 전의 일 · 폭로하면 명성을 잃고, 살인은 피해자 가문이 원수가 된다");
                    break;

                case IntrigueRowKind.Claim:
                    text.Append("명분이 있는 땅을 치면 세상의 비난이 덜하고, 그 땅을 빼앗는 순간 전쟁이 끝난다. 신하의 명분이면 그 땅이 그의 봉토가 된다.");
                    break;

                default:
                    text.Append("약점은 한 번 쓰면 사라지고, 살인·반역 같은 강한 약점은 한 해 뒤에 다시 쓸 수 있다.");
                    break;
            }
        }
        else
        {
            text.Append("아직 꾸미는 일도, 쥔 약점도 없다. 첩보 담당을 세우면 궁정과 첩보망이 닿는 궁정의 비밀이 드러난다.");
        }

        text.Append('\n').Append("표적: ").Append(mark is null ? "궁정·포로 쪽에서 사람을 고르면 표적이 된다" : $"{mark.Name} ({PeopleText.Post(mark.Post)})");
        House? house = _run!.Schemer is { } me ? world.HouseOf(me) : null;
        if (house is not null)
        {
            text.Append(" · 유산 ");
            for (int t = 0; t < House.LegacyTracks; t++)
            {
                var track = (LegacyTrack)t;
                text.Append(IntrigueText.Legacy(track)).Append(house.Legacy(track)).Append(t + 1 < House.LegacyTracks ? "·" : string.Empty);
            }
        }

        _detail!.Text = text.ToString();
    }

    private bool HandleIntrigueKey(InputEventKey key, CampaignWorld world, int f, int hoverRegion)
    {
        Character? me = _run!.Schemer;
        if (me is null)
        {
            Notice("음모를 꾸밀 사람이 없다");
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
                Notice("가주만이 유산을 세운다");
            }
            else if (house.Legacy(track) >= House.MaxLegacy || house.Renown < house.LegacyCost(track))
            {
                Notice($"{IntrigueText.Legacy(track)}: 위업 {house.LegacyCost(track)}이 든다 (지금 {house.Renown})");
            }
            else
            {
                _run.UnlockLegacy(house.Id, track);
                Notice($"{IntrigueText.Legacy(track)} 유산 · {IntrigueText.LegacyRule(track)}");
                GameAudio.Play("bookOpen", -8f, 100);
            }

            return true;
        }

        switch (key.Keycode)
        {
            case >= Key.Key1 and <= Key.Key4 when row is { Kind: IntrigueRowKind.CourtEvent }:
                _run.ChooseCourtEvent(row.Value.Id, (int)(key.Keycode - Key.Key1));
                GameAudio.Play("bookFlip_001", -8f, 100);
                return true;
            case Key.Y or Key.N when row is { Kind: IntrigueRowKind.Faction } && _run.RulesCourt:
                _run.AnswerFaction(row.Value.Id, key.Keycode == Key.Y);
                Notice(key.Keycode == Key.Y ? "요구를 받아들였다" : "요구를 물리쳤다 · 칼이 뽑힌다");
                return true;
            case Key.X when row is { Kind: IntrigueRowKind.Scheme }:
                _run.AbandonScheme(row.Value.Id);
                Notice("음모를 거두었다");
                return true;
            case Key.R when row is { Kind: IntrigueRowKind.Secret }:
                _run.ExposeSecret(me.Id, row.Value.Id);
                Notice("비밀을 세상에 퍼뜨렸다");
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
                    Notice(why switch { "cooldown" => "아직 다시 쓸 수 없다", "court" => "그 요구는 이 사람에게 통하지 않는다", "poor" => "털어 갈 은이 없다", _ => "쓸 수 없는 약점이다" });
                }

                return true;
            }

            case Key.P when row is { Kind: IntrigueRowKind.Claim } && _run.RulesCourt:
            {
                Claim claim = world.Claims[row.Value.Id];
                if (claim.Region >= 0 && world.PressableClaim(f, claim.Region) is not null)
                {
                    _run.PressClaim(claim.Region);
                    Notice($"{_run.RegionName(claim.Region)}의 명분을 내세워 군을 일으킨다");
                }

                return true;
            }

            case Key.M or Key.U or Key.H:
            {
                SchemeKind kind = key.Keycode == Key.M ? SchemeKind.Murder : key.Keycode == Key.U ? SchemeKind.Seduce : SchemeKind.Sway;
                if (mark is null)
                {
                    Notice("먼저 궁정이나 포로 쪽에서 표적을 고른다");
                    return true;
                }

                Begin(world, me, kind, mark.Id, -1, mark.Name);
                return true;
            }

            case Key.F:
                if (hoverRegion < 0)
                {
                    Notice("명분을 지어낼 땅 위에 마우스를 올린다");
                    return true;
                }

                Begin(world, me, SchemeKind.Fabricate, -1, hoverRegion, _run.RegionName(hoverRegion));
                return true;
            case Key.K:
            {
                int court = hoverRegion >= 0 ? world.Regions[hoverRegion].Owner : -1;
                if (court < 0)
                {
                    Notice("첩보망을 펼 궁정의 땅 위에 마우스를 올린다");
                    return true;
                }

                Begin(world, me, SchemeKind.Network, court, -1, _run.FactionName(court) + " 궁정");
                return true;
            }

            case Key.Z when _run.RulesCourt:
                if (mark is null || mark.Faction != f)
                {
                    Notice("궁정 쪽에서 내 신하를 골라 첩보 담당으로 세운다");
                    return true;
                }

                _run.AppointSpymaster(mark.Id);
                Notice($"{PeopleText.Object(mark.Name)} 첩보 담당으로 세웠다");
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
            Notice($"{label}: {IntrigueText.Scheme(kind)}을(를) 꾸미기 시작한다");
            GameAudio.Play("bookOpen", -8f, 100);
            return;
        }

        Notice(why switch
        {
            "busy" => $"음모는 한 번에 {CampaignWorld.MaxSchemesPerPerson}개까지",
            "already" => "이미 꾸미는 일이다",
            "unable" => "지금은 음모를 꾸밀 수 없다",
            _ => "그 표적에는 그 음모가 통하지 않는다",
        });
    }
}
