namespace Hanul.Sim.Campaign;

/// <summary>Independent responsibilities a player can hand to the existing campaign AI.</summary>
[Flags]
public enum CampaignDelegation
{
    None = 0,
    Armies = 1 << 0,
    Realm = 1 << 1,
    Court = 1 << 2,
    Diplomacy = 1 << 3,
    Battles = 1 << 4,
    Routine = 1 << 5,
    Government = Armies | Realm | Court | Diplomacy,
    All = Government | Battles | Routine,
}
