using Hanul.Sim.Campaign;

namespace Hanul.Shared.Mind;

/// <summary>A model's index is meaningful only against the exact campaign, traveller and visible facts it was given.
/// Presentation only; neither the model nor this snapshot changes simulation state.</summary>
public sealed class RoadAdviceSnapshot
{
    private readonly object _campaign;
    private readonly int _hero;
    private readonly int _place;
    private readonly RoadIntent _intent;
    private readonly bool _english;
    private readonly RoadLead[] _leads;
    private readonly string[] _facts;

    public RoadAdviceSnapshot(object campaign, int hero, int place, RoadIntent intent, bool english,
        IReadOnlyList<RoadLead> leads, IReadOnlyList<string> facts)
    {
        _campaign = campaign;
        _hero = hero;
        _place = place;
        _intent = intent;
        _english = english;
        _leads = leads.ToArray();
        _facts = facts.ToArray();
    }

    public RoadLead? Resolve(object campaign, int hero, int place, RoadIntent intent, bool english,
        IReadOnlyList<RoadLead> leads, IReadOnlyList<string> facts, int index)
    {
        if (!ReferenceEquals(_campaign, campaign) || _hero != hero || _place != place || _intent != intent
            || _english != english || (uint)index >= (uint)_leads.Length || _leads.Length != _facts.Length
            || !_leads.SequenceEqual(leads) || !_facts.SequenceEqual(facts, StringComparer.Ordinal))
        {
            return null;
        }

        return _leads[index];
    }
}
