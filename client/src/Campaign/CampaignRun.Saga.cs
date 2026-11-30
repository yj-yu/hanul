using System.Collections.Generic;
using Hanul.Client.Story;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>The run's side of the world saga: what the viewer has read, and the chronicle lines of beats and lore.</summary>
public sealed partial class CampaignRun
{
    private readonly Dictionary<(int, bool), string> _sagaText = new();

    /// <summary>Whether the opening prologue has played for this run (once, on a new game).</summary>
    public bool PrologueShown { get; set; }

    /// <summary>Lore entries the player has opened in the codex; the rest of what they know carries a "new" mark.</summary>
    public HashSet<int> ReadLore { get; } = new();

    /// <summary>How far into the saga log the viewer's cards have been shown.</summary>
    public int SagaShown { get; set; }

    /// <summary>Whether a saga beat belongs to what the viewer sees: the world's, their court's, or their own hero's.</summary>
    public bool Concerns(SagaEntry entry)
    {
        SagaBeatDef beat = World.SagaBeats[entry.Beat];
        return beat.Scope switch
        {
            SagaScope.World => true,
            SagaScope.Court => entry.Court >= 0 && entry.Court == ViewFaction,
            _ => HeroMode && entry.Hero == HeroId,
        };
    }

    /// <summary>Whether the viewer knows the lore entry: their court's knowledge and their hero's own.</summary>
    public bool KnowsLore(int lore) => World.KnowsLore(lore, ViewFaction, HeroMode ? HeroId : -1);

    /// <summary>The text of a beat in the saga log, with its names filled in when it first comes to be read.</summary>
    public string SagaText(int logIndex)
    {
        (int, bool) key = (logIndex, Loc.IsEnglish);
        if (!_sagaText.TryGetValue(key, out string? text))
        {
            text = Story.SagaText.Fill(this, World.SagaLog[logIndex]);
            _sagaText[key] = text;
        }

        return text;
    }

    private bool HiddenSaga(CampaignEvent e) => e.Kind switch
    {
        CampaignEventKind.SagaBeat => !ConcernsBeat(e),
        CampaignEventKind.LoreFound => !(e.CharacterA >= 0 ? HeroMode && e.CharacterA == HeroId : e.Faction >= 0 && e.Faction == ViewFaction),
        _ => false,
    };

    private bool ConcernsBeat(CampaignEvent e)
    {
        SagaBeatDef beat = World.SagaBeats[e.Value];
        return beat.Scope switch
        {
            SagaScope.World => true,
            SagaScope.Court => e.Faction >= 0 && e.Faction == ViewFaction,
            _ => HeroMode && e.CharacterA == HeroId,
        };
    }

    private string? DescribeSaga(CampaignEvent e, string when) => e.Kind switch
    {
        CampaignEventKind.SagaBeat => $"{when} · {Story.SagaText.Act(World.SagaBeats[e.Value].Act)} · {World.SagaBeats[e.Value].Names.Local()}",
        CampaignEventKind.LoreFound => Loc.F("{0} 도감에 새 이야기: {1} ({2})", when, World.LoreDefs[e.Value].Names.Local(), RegionName(e.Region)),
        _ => null,
    };
}
