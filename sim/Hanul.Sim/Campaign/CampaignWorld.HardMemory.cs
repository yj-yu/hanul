using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The land remembers how its court met hard times. A hard time the holder relieved leaves the region grateful for a
/// season: more order, and more young men who walk in to take the levy of the lord who fed them. One the holder left to
/// run its long course leaves it aggrieved: less order, fewer levies, and unrest that catches twice as easily. The memory
/// is owed to the court that held the land then and fades when another takes it.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Order a grateful region keeps for its court.</summary>
    public const int GratitudeOrder = 3;

    /// <summary>Days a region stays grateful.</summary>
    public const int GratitudeDays = 90;

    /// <summary>Whether the court's relief has reached a hard time now lasting in the region.</summary>
    public bool ReliefReached(int faction, int region)
    {
        for (int i = 0; i < _hardships.Count; i++)
        {
            if (_hardships[i].Region == region && _hardships[i].Relieved == faction && faction >= 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Percent of the usual levies a grateful region gives.</summary>
    public const int GratitudeRecruits = 120;

    /// <summary>Order an aggrieved region withholds.</summary>
    public const int GrievanceOrder = -3;

    /// <summary>Days a region stays aggrieved.</summary>
    public const int GrievanceDays = 60;

    /// <summary>Percent of the usual levies an aggrieved region gives.</summary>
    public const int GrievanceRecruits = 85;

    /// <summary>How many times more easily unrest (a hard time that costs order) breaks out in an aggrieved region.</summary>
    public const int GrievanceUnrest = 2;

    /// <summary>Days a hard time must have lasted, unrelieved, before the region holds it against its court.</summary>
    public const int GrievanceMinDays = 15;

    private readonly List<HardMemory> _memories = new();

    /// <summary>What the regions remember of their hard times, oldest first.</summary>
    public IReadOnlyList<HardMemory> HardMemories => _memories;

    /// <summary>What the region remembers of its present holder, or null when nothing (or only of a court gone from it).</summary>
    public HardMemory? MemoryOf(int region)
    {
        int owner = region >= 0 && region < _regions.Length ? _regions[region].Owner : -1;
        if (owner < 0)
        {
            return null;
        }

        for (int i = 0; i < _memories.Count; i++)
        {
            if (_memories[i].Region == region && _memories[i].Faction == owner && _memories[i].Until > Day)
            {
                return _memories[i];
            }
        }

        return null;
    }

    /// <summary>Percent of the usual levies the region gives for what it remembers of its holder.</summary>
    public int MemoryRecruits(int region) => MemoryOf(region) switch
    {
        { Grateful: true } => GratitudeRecruits,
        { Grateful: false } => GrievanceRecruits,
        _ => 100,
    };

    /// <summary>Lays down what the region keeps of a hard time that has just ended.</summary>
    private void Remember(Hardship ended)
    {
        HardshipDef def = HardshipList[ended.Def];
        int owner = _regions[ended.Region].Owner;
        if (def.Boon || owner < 0)
        {
            return;
        }

        bool grateful = ended.Relieved == owner;
        if (!grateful && (ended.Relieved >= 0 || Day - ended.Since < GrievanceMinDays))
        {
            // Someone else's grain fed them, or it was over too soon to blame anyone.
            return;
        }

        for (int i = 0; i < _memories.Count; i++)
        {
            if (_memories[i].Region == ended.Region)
            {
                _memories.RemoveAt(i);
                i--;
            }
        }

        _memories.Add(new HardMemory(ended.Region, owner, ended.Def, grateful, Day + (grateful ? GratitudeDays : GrievanceDays)));
        Note(new LifeNote(Tick, -1, LifeNoteKind.Remembered, ended.Def, grateful, Region: ended.Region, Detail: owner));
    }

    /// <summary>Drops the memories that have faded.</summary>
    private void ForgetMemories()
    {
        for (int i = 0; i < _memories.Count; i++)
        {
            if (_memories[i].Until <= Day)
            {
                _memories.RemoveAt(i);
                i--;
            }
        }
    }
}
