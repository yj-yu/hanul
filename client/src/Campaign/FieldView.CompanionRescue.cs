using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly record struct Rescue(int Person, int Captor, int Price);
    private Rescue? _rescue, _shownRescue, _pressedRescue;
    private int _rescueTick = -1;
    private float _rescueSince;
    private bool _rescueFocus;

    // Show one returning comrade. Prefer an actual offer to a refusal, then
    // use the existing order of battle. The report alone never frees anyone.
    private Rescue? FindRescuer()
    {
        if (_run is not { Hero: { Post: CharacterPost.Prisoner } hero } run ||
            hero.Region != _region || !_hasTown || Peek || _sea || OnWay) return null;
        Rescue? witness = null;
        var reports = run.CompanyBattle;
        for (int i = 0; i < reports.Count; i++)
        {
            var battle = reports[i];
            if (battle.Won || battle.Fallen || battle.Captive || battle.Region != _region
                || battle.Tick > run.World.Tick || run.World.CharacterById(battle.Person) is not { } friend) continue;
            int price = run.World.CompanionRescuePrice(hero, friend);
            if (price > 0) return new(friend.Id, hero.HeldBy, price);
            if (price == 0) witness ??= new(friend.Id, hero.HeldBy, 0);
        }
        return witness;
    }

    // The same visitor slot becomes a moving shoulder on release. Start outside
    // the watch, on the same walkable strip as the leader. A refusal turns away.
    private GateWalker? RescueWalk(Character friend, bool helps)
    {
        _rescueSince = _time;
        _rescueFocus = true;
        ReadOnlySpan<Vector2> directions = [new(-1, -.12f), new(1, -.12f), new(-1, .42f),
            new(1, .42f), new(-1, -.62f), new(1, -.62f)];
        Vector2? fallback = null;
        foreach (Vector2 step in directions)
        {
            Vector2 near = _hero + step * 25;
            if (!Clear(near) || !CanWalkStraight(near, _hero)) continue;
            fallback ??= near;
            for (int length = 68; length >= 44; length -= 12)
            {
                Vector2 far = _hero + step * length;
                if (!Clear(far) || !CanWalkStraight(far, near)) continue;
                var (start, goal) = helps ? (far, near) : (near, far);
                return new(friend, start, goal, UiFx.Still ? goal : start);
            }
        }
        if ((fallback ?? WaitingVerge(stranded: true)) is not { } foot) return null;
        return new(friend, foot, foot, foot);

        bool Clear(Vector2 foot) => Walkable(foot) && !NearGatePost(foot)
            && !CrowdsCompanions(foot) && !_watchFeet.Any(p => p?.DistanceSquaredTo(foot) < 15 * 15);
    }

    private string? CaptiveFriendHint()
    {
        _shownRescue = null;
        if (_stranded is not { } guest || _rescue is not { } offer || offer.Person != guest.Person.Id
            || _run is not { } run || _paintedWorldTick < 0) return null;
        if (_exchanging?.Tick == run.World.Tick) return null;
        string who = run.PersonName(offer.Person);
        if (offer.Price == 0)
            return Loc.IsEnglish ? $"{who}\n“I won’t pay your ransom.”" : $"{who}\n“몸값은 내지 않겠소.”";
        if (guest.Moving) return Loc.IsEnglish ? $"{who} is coming back" : $"{who} · 돌아오는 중";
        _shownRescue = offer;
        return Loc.IsEnglish ? $"E Accept {who}’s help\nThey pay {offer.Price} silver and rejoin"
            : $"E {who}의 손을 잡는다\n길벗이 몸값 {offer.Price}푼을 내고 합류";
    }

    private bool TryMeetCompanion(Vector2? pointer)
    {
        if (_shownRescue is not { } offer || _run is not { } run || _fieldActionCaption is not { Visible: true }
            || _stranded is not { Moving: false } guest || guest.Person.Id != offer.Person
            || pointer is { } point && PointedFieldPerson(point) != StrandedPick) return false;
        if (_exchanging?.Tick == run.World.Tick || FindRescuer() != offer || run.AwaitingBattle != null || run.AutoResolvingBattle != null) return false;
        _shownRescue = null;
        _exchanging = (offer.Person, run.World.Tick);
        run.AcceptCompanionRescue(offer.Person, offer.Captor, offer.Price);
        StepPausedField(run);
        return true;
    }
}
