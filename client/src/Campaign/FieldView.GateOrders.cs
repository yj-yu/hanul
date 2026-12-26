using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // No new objective is stored. Re-read the troops on known roads whenever
    // the band changes allegiance, including after a load or a contract ending.
    private RoadSign? MusterRoad
    {
        get
        {
            RoadSign? best = null;
            int score = 0;
            foreach (var sign in _roadSigns)
            {
                if (!sign.Bounds.HasArea() || sign.Report == null) continue;
                int priority = SortiePriority(sign.Exit.Region);
                if (priority <= score) continue;
                best = sign;
                score = priority;
            }
            return best;
        }
    }

    private enum StandardOrder { Hire, Quit, Outlaw }
    private sealed record Terms(Army Band, int Gate, int Hero, int Court, StandardOrder Order, int Pay, int Danger);
    private Terms? _terms;
    private Rect2 _hireHint, _outlawHint;
    private (Army Band, int Gate, int Tick)? _signedAt;

    private bool AtStandard => _nearGate && _bond == null && _walkTo == null && !_moving
        && !OnContact && !Peek && GuideInput && ReadySortie is { Faction: < 0, Outlaw: false }
        && _run!.Hero is { Post: CharacterPost.Captain };

    private Terms? StandardTerms(bool outlaw)
    {
        if (!AtStandard || _run is not { Hero: { } captain } run || ReadySortie is not { } band) return null;
        var world = run.World;
        if (_signedAt is { } last && last == (band, _region, world.Tick)) return null;
        int court = band.Employer >= 0 ? band.Employer : world.Regions[_region].Owner;
        var order = outlaw ? StandardOrder.Outlaw : band.Employer >= 0 ? StandardOrder.Quit : StandardOrder.Hire;
        if (outlaw && world.OutlawObstacle(captain) != null
            || order == StandardOrder.Hire && world.ContractObstacle(court, captain) != null) return null;

        int danger = 0;
        if (order != StandardOrder.Quit)
        {
            bool Known(int i) => (uint)i < (uint)world.RegionCount && run.Explorer?.Regions[i] != RegionKnowledge.Unknown;
            foreach (Army other in world.Armies)
            {
                if (other.Node < 0 && (!Known(other.EdgeFrom) || !Known(other.EdgeTo))) continue;
                if (!world.InGateContact(band, other)) continue;
                if (outlaw ? !other.Outlaw : world.HostileTo(other, court)) danger += other.Strength;
            }
        }
        return new Terms(band, _region, captain.Id, court, order,
            order == StandardOrder.Hire ? world.ContractPayFor(band, court) : 0, danger);
    }

    private void InspectStandard(bool outlaw)
    {
        if (!AtStandard) return;
        _terms = StandardTerms(outlaw);
        if (_terms == null) Toast(Loc.IsEnglish ? "No contract here." : "지금 이곳에서 맡을 의뢰가 없소.");
        QueueRedraw();
    }

    private string? StandardAction(string? fallback)
    {
        if (_terms is not { } seen) return fallback;
        if (!AtStandard || seen.Band != GateCompany || seen.Gate != _region)
        {
            _terms = null;
            return fallback;
        }
        bool en = Loc.IsEnglish;
        string court = seen.Court < 0 ? "" : _run!.FactionName(seen.Court);
        string danger = seen.Danger == 0 ? "" : en ? $"\n{seen.Danger} foes within reach" : $"\n바로 앞 적군 {seen.Danger}명";
        return seen.Order switch
        {
            StandardOrder.Outlaw when seen.Band.Employer >= 0 => (en ? "E Turn outlaw\nBreak contract · All courts hostile"
                : "E 산적이 된다\n의뢰 해지 · 모든 궁정과 적대") + danger,
            StandardOrder.Outlaw => (en ? "E Turn outlaw\nAll courts turn against you" : "E 산적이 된다\n모든 궁정과 적대") + danger,
            StandardOrder.Quit => en ? $"E Leave {court}\nGive up army pay" : $"E {court} 의뢰 해지\n급료를 포기한다",
            _ => (en ? $"E Fight for {court}\n{CampaignWorld.ContractDays} days · {seen.Pay} silver/day"
                : $"E {court} 편에 선다\n{CampaignWorld.ContractDays}일 · 하루 은 {seen.Pay}") + danger,
        };
    }

    private bool StandardKey(InputEventKey key)
    {
        if (!key.Pressed || GateCompany is not { Faction: < 0, Outlaw: false }
            || _run?.Hero is not { Post: CharacterPost.Captain }) return false;
        string? action = Hotkeys.Match(key, HotkeyScope.HeroMap);
        if (action is "hero.contract" or "hero.outlaw")
        {
            if (!key.Echo)
            {
                if (AtStandard) InspectStandard(action == "hero.outlaw");
                else Toast(Loc.IsEnglish ? "Stop at the gate first." : "성문 앞에 멈춰 군기를 살피시오.");
            }
            return true;
        }
        if (!AtStandard || _terms is not { } seen || key.ShiftPressed || key.CtrlPressed || key.AltPressed || key.MetaPressed) return false;
        if (key.Keycode == Key.Escape)
        {
            _terms = null;
            return true;
        }
        if (key.Keycode is not (Key.E or Key.Enter or Key.KpEnter)) return false;
        if (key.Echo || _fieldActionCaption is not { Visible: true } ||
            _fieldActionText.Text != StandardAction(null)) return true;
        _terms = null;
        var run = _run!;
        if (seen != StandardTerms(seen.Order == StandardOrder.Outlaw))
        {
            Toast(Loc.IsEnglish ? "Orders changed. Check the standard again." : "상황이 바뀌었소. 군기를 다시 살피시오.");
            return true;
        }
        _signedAt = (seen.Band, _region, run.World.Tick);
        if (seen.Order == StandardOrder.Outlaw) run.TurnOutlaw();
        else run.Contract(seen.Order == StandardOrder.Hire ? seen.Court : -1);
        StepPausedField(run);
        ClearCrossroads();
        GameAudio.UiConfirm();
        QueueRedraw();
        return true;
    }

    // The same flag is also the entrance to the barracks. Leave its own
    // caption and the body of the standard clickable for the original walk.
    private void DrawStandardOrders()
    {
        _hireHint = _outlawHint = default;
        if (!AtStandard || _musterFlag is not { } flag || flag.Army != GateCompany) return;
        var run = _run!;
        int court = flag.Army.Employer;
        bool hired = court >= 0;
        if (!hired) court = run.World.Regions[_region].Owner;
        bool offer = hired || run.World.ContractObstacle(court, run.Hero!) == null;
        var offset = FlagOffset(flag.Side);
        var post = SpatialActive ? _spatial!.StandardCentre(flag.Feet, offset) : flag.Feet - _camera + offset;
        bool en = Loc.IsEnglish;
        string hire = Hotkeys.Caption("hero.contract") + "  " +
            (hired ? run.FactionName(court) : en ? "Contract" : "의뢰");
        string rebel = Hotkeys.Caption("hero.outlaw") + (en ? "  Outlaw" : "  산적행");
        var font = PixelFont.Small;
        float WidthOf(string line) => Mathf.Ceil(font.GetStringSize(line, fontSize: PixelFont.SmallSize).X) + 14;
        float h = Mathf.Ceil(font.GetHeight(PixelFont.SmallSize)) + 8;
        float w = offer ? WidthOf(hire) + 2 : 0;
        float full = w + WidthOf(rebel);
        float x = Mathf.Clamp(post.X + 17, 6, Width - full - 6);
        for (int i = 0; i < 6; i++)
        {
            float y = Mathf.Round(post.Y + (i % 2 == 0 ? 1 : -1) * (i + 1) / 2 * (h + 3));
            var rect = new Rect2(x, y - h / 2, full, h);
            if (rect.Position.Y < FieldHeaderHeight || rect.End.Y > Height - 4 || _captionClockBounds.Intersects(rect)
                || _musterHint.Intersects(rect) || FieldActionOverlaps(rect) || SwallowOverlaps(rect)
                || rect.Grow(13).HasPoint(post)) continue;
            if (offer) _hireHint = BirdCaption(new Vector2(x + (w - 2) / 2, y), hire);
            _outlawHint = BirdCaption(new Vector2(x + w + (full - w) / 2, y), rebel);
            _regionalPlaques.Add(rect.Grow(3));
            return;
        }
    }
}

public sealed partial class CampaignRun
{
    // StepOnce tests for a battle *before* it applies the order. A fight
    // created by that order at a paused gate must be offered without
    // issuing a second tick or taking over delegated battles.
    internal void CheckPausedEncounter()
    {
        if (World.PendingBattles.Count == 0 || Time.Running || !FightOwnBattles || FightingElsewhere
            || AwaitingBattle != null || AutoResolvingBattle != null || Delegates(CampaignDelegation.Battles)) return;
        foreach (var battle in World.PendingBattles)
        {
            if (_answeredBattles.Contains(battle.Id) || !InvolvesPlayer(battle)) continue;
            AwaitingBattle = battle;
            break;
        }
    }
}
