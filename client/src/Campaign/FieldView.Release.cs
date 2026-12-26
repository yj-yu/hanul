using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // A marker click orders a walk, never a payment. Only a fresh press
    // after arrival can accept the terms shown beside this particular rope.
    private sealed record ReleaseOffer(int Person, int Captor, int Price, int Total, Vector2 Feet);
    private ReleaseOffer? _bond;
    private (int Person, int Tick)? _exchanging;

    private bool ReleaseKey(InputEventKey key)
    {
        if (!key.Pressed || key.AltPressed || key.CtrlPressed || key.MetaPressed ||
            !GuideInput || OnContact || OnWay || Peek) return false;
        if (key.ShiftPressed && key.Keycode == Key.Q)
        {
            int start = _bond == null ? 0 : _companyFile.FindIndex(p => p.Person.Id == _bond.Person) + 1;
            int first = -1;
            for (int i = 0; i < _companyFile.Count; i++)
            {
                int at = (start + i) % _companyFile.Count;
                if (_companyFile[at].Loss is not { Captive: true }) continue;
                if (first < 0) first = at;
                if (_run!.World.CompanionReleasePrice(_run.Hero!, _companyFile[at].Person) < 0) continue;
                first = at;
                break;
            }
            if (first >= 0)
            {
                if (!key.Echo) ApproachBond(first);
                return true;
            }
        }
        if (_bond == null || key.ShiftPressed) return false;
        if (key.Keycode == Key.Escape)
        {
            if (!key.Echo) CancelFieldWalk();
            return true;
        }
        if (key.Keycode is not (Key.E or Key.Enter or Key.KpEnter)) return false;
        if (!key.Echo && _walkTo == null && _fieldActionCaption is { Visible: true }) PayRelease(_bond);
        return true;
    }

    // Godot can keep the last tooltip open until the pointer moves. Keyboard
    // orders change the camera and can even release the person under it.
    private Control? _companyTip;

    public override Control? _MakeCustomTooltip(string forText)
    {
        if (string.IsNullOrEmpty(forText) || !_companyFile.Exists(p => p.Loss is { Captive: true }))
            return null;
        _companyTip = Widgets.Text(forText, TextStyle.Small, Vector2.Zero, color: UiPalette.Cream);
        return _companyTip;
    }

    private string BondTooltip(Character person)
    {
        var run = _run!;
        string name = run.PersonName(person.Id), court = run.FactionName(person.HeldBy);
        string held = Loc.IsEnglish ? $"{name} · Held by {court}" : $"{name} · {court}의 포로";
        int price = run.World.CompanionReleasePrice(run.Hero!, person);
        if (price < 0) return held;
        return held + (Loc.IsEnglish ? $"\nShift+Q  Approach · Your share {price} silver"
            : $"\nShift+Q  포승에 다가가기 · 내 몫 {price}푼");
    }

    private void ApproachBond(int rank)
    {
        if (!GuideInput || OnContact || _run is not { } run || LocalFieldHero is not { } hero || Peek || _exchanging != null) return;
        if (GodotObject.IsInstanceValid(_companyTip) && _companyTip!.IsInsideTree()
            && _companyTip.GetWindow() is PopupPanel popup) popup.Hide();
        _companyTip = null;
        var (slot, captive, report) = _companyFile[rank];
        if (_followerMotion[slot].Gait.Person != captive.Id) return;
        if (report is not { Captive: true })
        {
            Toast($"{run.PersonName(captive.Id)} · {Loc.T("전사 소식")}");
            return;
        }
        int price = run.World.CompanionReleasePrice(hero, captive);
        if (price < 0)
        {
            CancelFieldWalk();
            Toast(run.World.CompanionCount(hero.Id) >= CampaignWorld.CompanionSlots(hero)
                ? Loc.IsEnglish ? "There is no room in your company." : "길벗을 맞을 자리가 없소."
                : BondTooltip(captive));
            return;
        }

        Vector2 feet = _followerMotion[slot].Feet;
        var offer = new ReleaseOffer(captive.Id, captive.HeldBy, price, run.World.CompanionReleaseTotal(captive), feet);
        Vector2 direction = feet.DirectionTo(_hero);
        if (direction == Vector2.Zero) direction = Vector2.Left;
        // Stand off the knot so it remains visible and the freed person
        // can take the same, traversable last step back to the player.
        Vector2 stop = feet;
        for (int i = 0; i < 8; i++)
        {
            Vector2 attempt = feet + direction.Rotated((i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * Mathf.Pi / 4f) * 19;
            if (!Walkable(attempt) || !CanWalkStraight(feet, attempt) || NearGatePost(attempt)) continue;
            if (_companyFile.Any(p => p.Loss != null && p.Slot != slot &&
                _followerMotion[p.Slot].Feet.DistanceSquaredTo(attempt) < 16 * 16)) continue;
            stop = attempt;
            break;
        }

        if (WalkToFieldPoint(stop, () => FaceTravel(feet - _hero))) _bond = offer;
    }

    private string? BondAction(string? fallback)
    {
        if (_exchanging is { } pending && _run!.World.Tick > pending.Tick)
            _exchanging = null;
        if (_bond is not { } offer)
        {
            if (_nearGate && fallback != null && _companyFile.Exists(p => p.Loss is { Captive: true }))
                return fallback + (Loc.IsEnglish ? "   Shift+Q Rope" : "   Shift+Q 포승");
            return fallback;
        }
        var run = _run!;
        if (run.World.CharacterById(offer.Person) is not { IsAlive: true, Post: CharacterPost.Prisoner } person ||
            person.HeldBy != offer.Captor || !_companyFile.Exists(p => p.Person.Id == offer.Person && p.Loss != null))
        {
            CancelFieldWalk();
            return fallback;
        }
        if (_walkTo.HasValue) return null;
        string name = run.PersonName(offer.Person);
        int shortfall = offer.Price - run.Hero!.Silver;
        if (shortfall > 0)
            return Loc.IsEnglish ? $"{name} · Need {shortfall} more silver" : $"{name} · 은 {shortfall}푼 부족";
        int share = offer.Total - offer.Price;
        return Loc.IsEnglish ? $"E Pay {offer.Price} silver\n{name} offers {share}"
            : $"E 몸값 {offer.Price}푼 건네기\n{name}의 몫 {share}푼";
    }

    private void PayRelease(ReleaseOffer offer)
    {
        if (_run is not { } run || LocalFieldHero is not { } hero || _exchanging != null) return;
        var world = run.World;
        if (world.CharacterById(offer.Person) is not { } captive || captive.HeldBy != offer.Captor
            || _hero.DistanceSquaredTo(offer.Feet) > Reach * Reach
            || world.CompanionReleasePrice(hero, captive) != offer.Price
            || world.CompanionReleaseTotal(captive) != offer.Total
            || !run.CompanyBattle.Any(p => p.Person == offer.Person && p.Captive && p.Refuge == _region))
        {
            CancelFieldWalk();
            Toast(Loc.T("지금은 할 수 없다"));
            return;
        }
        if (hero.Silver < offer.Price)
        {
            Toast(Loc.IsEnglish ? "I can wait. Come back with the rest." : "기다릴 테니 모자란 돈을 구해 오시오.");
            return;
        }
        CancelFieldWalk();
        _exchanging = (offer.Person, world.Tick);
        run.RedeemCompanion(offer.Person, offer.Captor, offer.Price);
        StepPausedField(run);
    }

    private void ObserveRelease(CampaignEvent entry)
    {
        if (entry.Kind != CampaignEventKind.CompanionJoined || _exchanging?.Person != entry.CharacterA ||
            entry.CharacterB != _run?.HeroId) return;
        _exchanging = null;
        if (!Active || !Visible || _region != entry.Region) return;
        GameAudio.PlayOneOf("handleCoins", 2, -4f, 300);
    }
}
