using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private readonly List<CompanionPay> _companyPay = new();

    // Once at midnight, before any scene observes the new day. A drifter's
    // last known stop survives the following paydays while they stay there.
    private void CollectPay()
    {
        _companyPay.RemoveAll(p => !p.Fits(World, HeroId));
        foreach (var item in World.DailyPay)
            if (item.Hero == HeroId && item.Fits(World, HeroId))
                _companyPay.Add(item);
    }

    private void ForgetFormerCompanion(int person) =>
        _companyPay.RemoveAll(p => p.Person == person && p.Left && p.Tick < World.Tick);

    internal CompanionPay? DayPay(int person)
    {
        foreach (var p in _companyPay)
            if (p.Person == person && p.Fits(World, HeroId)) return p;
        return null;
    }

    internal int StrandedAt(int region)
    {
        if (_companyPay.Count == 0 || region < 0 || Hero is not { IsAlive: true } hero
            || StationaryTownOf(hero) != region || hero.Post == CharacterPost.Prisoner || World.IsJailed(hero))
            return -1;
        CompanionPay? best = null;
        foreach (var p in _companyPay)
        {
            if (!p.Left || p.Region != region || !p.Fits(World, HeroId)
                || World.CharacterById(p.Person) is not { Army: < 0 } other || StationaryTownOf(other) != region
                || World.IsHero(p.Person) || World.IsOfficer(other) || World.IsBusy(other) || World.IsAsleep(other)
                || World.MissionOf(other.Id) != null) continue;
            if (best == null || p.Tick > best.Tick || p.Tick == best.Tick && p.Person < best.Person) best = p;
        }
        return best?.Person ?? -1;
    }

    internal bool BesideGate(Character actor, Character other) =>
        actor.Id == HeroId && InFields?.Invoke() == true && other.Id == StrandedAt(other.Region);
}
