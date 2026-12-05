using Hanul.Sim.Battle;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Items and deeds: what people carry and what they have done. Items are forged from content, change hands by loot,
/// gift and inheritance, shape a general's battle numbers while equipped and add to a house's prestige while held.
/// Deeds are the chronicle every person keeps of their own life.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Chance in a hundred that a won battle yields a piece of the loser's gear.</summary>
    public const int LootChance = 25;

    /// <summary>Chance in a hundred that the vault of a captured seat holds a treasure.</summary>
    public const int VaultChance = 35;

    /// <summary>Chance in a hundred that a captured lesser region hides something worth taking.</summary>
    public const int CacheChance = 10;

    public const int WarBannerStitchLimit = 3;
    public const int WarBannerMoralePerStitch = 10;

    private static readonly ContentId WarBanner = ContentId.Parse("core:item/crafted_war_banner");

    private readonly List<Item> _items = new();

    /// <summary>Victories stitched into the war banner, or null for other items.</summary>
    public static int? WarBannerStitches(Item item) =>
        item.Def == WarBanner ? Math.Clamp(item.Legend, 0, WarBannerStitchLimit) : null;

    /// <summary>Look up equipped banners once per upkeep, even when several armies are resting.</summary>
    private Dictionary<int, int>? EquippedWarBannerBonuses()
    {
        Dictionary<int, int>? bonuses = null;
        foreach (Item item in _items)
        {
            if (!item.Equipped || item.Owner < 0 || WarBannerStitches(item) is not int stitches || stitches == 0)
            {
                continue;
            }

            (bonuses ??= new())[item.Owner] = stitches * WarBannerMoralePerStitch;
        }

        return bonuses;
    }

    /// <summary>Every item ever forged, in id order; lost ones lie in a region with no owner.</summary>
    public IReadOnlyList<Item> Items => _items;

    public Item? ItemById(int id) => id >= 0 && id < _items.Count ? _items[id] : null;

    public ItemDef ItemDefOf(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return _content.GetItem(item.Def);
    }

    /// <summary>Appends the person's items, in id order, to <paramref name="into"/> and returns how many were added.</summary>
    public int ItemsOf(Character person, List<Item> into)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(into);
        int added = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].Owner == person.Id)
            {
                into.Add(_items[i]);
                added++;
            }
        }

        return added;
    }

    /// <summary>The item the person has equipped in the slot, or null.</summary>
    public Item? EquippedIn(Character person, ItemSlot slot)
    {
        ArgumentNullException.ThrowIfNull(person);
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            if (item.Owner == person.Id && item.Equipped && _content.GetItem(item.Def).Slot == slot)
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>What the person's equipped items add to an ability.</summary>
    public int AbilityBonus(Character person, Ability ability)
    {
        ArgumentNullException.ThrowIfNull(person);
        string key = AbilityKey(ability);
        int bonus = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            if (item.Owner == person.Id && item.Equipped && _content.GetItem(item.Def).Abilities.TryGetValue(key, out int shift))
            {
                bonus += shift + StageAbility(item, shift);
            }
        }

        return bonus + SetAbilityBonus(person, key) + OathAbilityBonus(person, key) + BookAbilityBonus(person, key);
    }

    /// <summary>The ability as the world feels it: the person's own plus what they wear, within 1..100.</summary>
    public int EffectiveAbility(Character person, Ability ability) =>
        Math.Clamp(person.Get(ability) + AbilityBonus(person, ability), Character.MinAbility, Character.MaxAbility);

    private static string AbilityKey(Ability ability) => ability switch
    {
        Ability.Valour => "valour",
        Ability.Wisdom => "wisdom",
        Ability.Command => "command",
        Ability.Governance => "governance",
        _ => "charm",
    };

    // ---------------------------------------------------------------- forging and moving

    /// <summary>
    /// A new item enters the world in <paramref name="owner"/>'s hands (or lying in <paramref name="region"/>), bound to
    /// <paramref name="heirloomHouse"/> if given. Tests forge directly; the world forges at creation, after victories and in captured vaults.
    /// </summary>
    internal Item Forge(ItemDef def, Character? owner, int heirloomHouse = -1, int region = -1)
    {
        ArgumentNullException.ThrowIfNull(def);
        var item = new Item(_items.Count, def.Id, Day) { Heirloom = heirloomHouse, Region = region };
        _items.Add(item);
        if (owner is not null)
        {
            GiveTo(item, owner);
        }

        return item;
    }

    /// <summary>A kind of item of the culture (or a ware of no culture when none is given) within the tiers, one of which does not already exist if unique; null when nothing fits.</summary>
    private ItemDef? DrawItem(ContentId? culture, int minTier, int maxTier)
    {
        var candidates = new List<ItemDef>();
        foreach (ItemDef def in _content.Items)
        {
            if (def.Tier < minTier || def.Tier > maxTier || def.Chart is not null || def.Crafted || KeptByLandmark(def.Id) || IsTrophy(def.Id))
            {
                continue;
            }

            if (def.Culture is { } origin && (culture is null || origin != culture.Value))
            {
                continue;
            }

            if (def.Unique && Exists(def.Id))
            {
                continue;
            }

            candidates.Add(def);
        }

        return candidates.Count == 0 ? null : Random.Pick(candidates);
    }

    private bool Exists(ContentId def)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].Def == def)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The item passes into <paramref name="to"/>'s hands; it is worn at once if the slot is free or it is the better piece.</summary>
    private void GiveTo(Item item, Character to)
    {
        if (item.Owner != to.Id)
        {
            CloseLocalCraftSale(item);
        }

        item.Owner = to.Id;
        item.Equipped = false;
        item.Region = -1;
        ItemDef def = _content.GetItem(item.Def);
        if (def.Slot != ItemSlot.Treasure)
        {
            Item? worn = EquippedIn(to, def.Slot);
            if (ImprovesGearSlot(def, worn))
            {
                if (worn is not null)
                {
                    worn.Equipped = false;
                }

                item.Equipped = true;
            }
        }

        Record(to, DeedKind.GotItem, item.Id);
    }

    private bool ImprovesGearSlot(ItemDef def, Item? worn) => worn is null || ItemDefOf(worn).Tier < def.Tier;

    /// <summary>The item is left lying where its holder fell or vanished.</summary>
    internal static void Drop(Item item, int region)
    {
        CloseLocalCraftSale(item);
        item.Owner = -1;
        item.Equipped = false;
        item.Region = Math.Max(0, region);
    }

    /// <summary>The victor takes everything the beaten general carried except the heirlooms of their house.</summary>
    internal void Plunder(Character loser, Character? winner, int region)
    {
        ArgumentNullException.ThrowIfNull(loser);
        if (winner is null || !winner.IsAlive || winner.Id == loser.Id)
        {
            return;
        }

        var carried = new List<Item>();
        ItemsOf(loser, carried);
        for (int i = 0; i < carried.Count; i++)
        {
            Item item = carried[i];
            if (item.Heirloom >= 0)
            {
                continue;
            }

            GiveTo(item, winner);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.ItemTaken, region, -1, -1, winner.Faction, winner.Id, loser.Id, -1, item.Id));
        }
    }

    /// <summary>
    /// A victory makes the winner's gear famous and may yield a piece of the loser's: plain wares usually, fine work
    /// now and then, and more often against a renowned general.
    /// </summary>
    private void LootAfterVictory(Character winner, Character? loser, ContentId loserCulture, int region)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            if (_items[i].Owner == winner.Id && _items[i].Equipped)
            {
                _items[i].Legend++;
                GainRenown(_items[i], VictoryRenown, ItemMarkKind.Victory, region);
            }
        }

        int chance = LootChance + (loser is not null && loser.Fame >= 30 ? 10 : 0);
        if (Random.NextInt(100) >= chance)
        {
            return;
        }

        int maxTier = Random.NextInt(100) < 30 ? 2 : 1;
        ItemDef? def = DrawItem(loserCulture, 1, maxTier);
        if (def is null)
        {
            return;
        }

        Item found = Forge(def, winner);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ItemFound, region, -1, -1, winner.Faction, winner.Id, -1, -1, found.Id));
    }

    /// <summary>
    /// The new master of a region picks up whatever was left lying there and searches the vault: a seat holds a
    /// treasure one time in three, a lesser town hides something one time in ten.
    /// </summary>
    private void SearchVault(int region, int captor)
    {
        Character? lord = ValidFaction(captor) ? RulerOf(captor) : null;
        if (lord is null)
        {
            return;
        }

        for (int i = 0; i < _items.Count; i++)
        {
            Item lying = _items[i];
            if (lying.Owner < 0 && lying.Region == region)
            {
                GiveTo(lying, lord);
                _events.Add(new CampaignEvent(Tick, CampaignEventKind.ItemFound, region, -1, -1, captor, lord.Id, -1, -1, lying.Id));
            }
        }

        int previous = _regions[region].Owner;
        bool seat = ValidFaction(previous) && CapitalOf(previous) == region;
        if (Random.NextInt(100) >= (seat ? VaultChance : CacheChance))
        {
            return;
        }

        ItemDef? def = DrawItem(_regionData[region].Culture, seat ? 2 : 1, seat ? 3 : 2);
        if (def is null)
        {
            return;
        }

        Item found = Forge(def, lord);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ItemFound, region, -1, -1, captor, lord.Id, -1, -1, found.Id));
    }

    /// <summary>
    /// What the dead held moves on: heirlooms to the head of their house, the rest to the spouse, the eldest child,
    /// the house head or the ruler they served; with nobody to take it, a piece is lost where they died until
    /// someone captures that ground.
    /// </summary>
    private void InheritItems(Character late, int region)
    {
        var held = new List<Item>();
        if (ItemsOf(late, held) == 0)
        {
            return;
        }

        House? house = HouseOf(late);
        Character? head = house is null ? null : Living(house.Head, late);
        Character? spouse = Living(late.Spouse, late);
        Character? eldest = null;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && (person.Father == late.Id || person.Mother == late.Id) && (eldest is null || person.BirthDay < eldest.BirthDay))
            {
                eldest = person;
            }
        }

        Character? ruler = ValidFaction(late.Faction) ? Living(_factions[late.Faction].Ruler, late) : null;
        for (int i = 0; i < held.Count; i++)
        {
            Item item = held[i];
            Character? to = item.Heirloom >= 0 ? head : spouse ?? eldest ?? head ?? ruler;
            if (to is null)
            {
                Drop(item, region);
                continue;
            }

            GiveTo(item, to);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.ItemInherited, region, -1, -1, to.Faction, to.Id, late.Id, -1, item.Id));
        }
    }

    private Character? Living(int id, Character not)
    {
        Character? person = CharacterById(id);
        return person is not null && person.IsAlive && person.Id != not.Id ? person : null;
    }

    /// <summary>Prestige the house draws each year from the treasures its living members hold.</summary>
    private int ItemPrestigeOf(House house)
    {
        int total = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            Character? holder = CharacterById(item.Owner);
            if (holder is not null && holder.IsAlive && holder.House == house.Id)
            {
                total += _content.GetItem(item.Def).Prestige + StagePrestige(item);
            }
        }

        return total;
    }

    /// <summary>Battle numbers an equipped set adds on top of the archetype: percent of hp and attack, flat defense, percent of speed.</summary>
    private (int Hp, int Attack, int Defense, int Speed) GearBonus(Character person, GeneralStats archetype)
    {
        int hp = 0;
        int attack = 0;
        int defense = 0;
        int speed = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            if (item.Owner != person.Id || !item.Equipped)
            {
                continue;
            }

            ItemDef def = _content.GetItem(item.Def);
            hp += archetype.Hp * def.HpPercent / 100;
            attack += archetype.Attack * def.AttackPercent / 100;
            defense += def.Defense;
            speed += def.SpeedPercent;
            (int stageHp, int stageAttack, int stageSpeed) = StageGear(item, def, archetype);
            hp += stageHp;
            attack += stageAttack;
            speed += stageSpeed;
        }

        foreach (ItemSetBonus set in SetBonuses(person))
        {
            hp += archetype.Hp * set.HpPercent / 100;
            attack += archetype.Attack * set.AttackPercent / 100;
            defense += set.Defense;
            speed += set.SpeedPercent;
        }

        return (hp, attack, defense, speed);
    }

    // ---------------------------------------------------------------- commands

    /// <summary>The ruler hands one of their own pieces to a grown person of the court; an heirloom only to one of its house. Loyalty and friendship rise with the tier.</summary>
    public bool CanGiveCourtItem(int faction, Item item, Character recipient) =>
        ValidFaction(faction) && RulerOf(faction) is { } ruler && item.Owner == ruler.Id
        && recipient.IsAlive && recipient.Faction == faction && recipient.Id != ruler.Id && AdultPost(recipient.Post)
        && (item.Heirloom < 0 || recipient.House == item.Heirloom);

    private void GiveItem(GiveItemCommand command)
    {
        int f = command.PlayerId;
        Character? ruler = ValidFaction(f) ? RulerOf(f) : null;
        Item? item = ItemById(command.ItemId);
        Character? to = CharacterById(command.CharacterId);
        if (ruler is null || item is null || to is null || !CanGiveCourtItem(f, item, to))
        {
            return;
        }

        ItemDef def = _content.GetItem(item.Def);
        GiveTo(item, to);
        to.Loyalty = Math.Min(Character.MaxLoyalty, to.Loyalty + 4 * def.Tier);
        to.ChangeRelation(ruler.Id, 6 * def.Tier);
        ruler.ChangeRelation(to.Id, 2 * def.Tier);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.ItemGiven, LocationOf(to), -1, -1, f, to.Id, ruler.Id, -1, item.Id));
    }

    /// <summary>The holder wears or puts away a piece; wearing one takes off whatever filled the slot.</summary>
    /// <summary>A court equips its own people; a wandering hero can equip their own gear.</summary>
    public bool CanEquipItem(int playerId, Item item) =>
        CharacterById(item.Owner) is { IsAlive: true } owner
        && owner.Post != CharacterPost.Prisoner
        && ((HeroOf(playerId) == owner.Id && IsHero(owner.Id)) || (ValidFaction(playerId) && owner.Faction == playerId))
        && _content.GetItem(item.Def).Slot != ItemSlot.Treasure;

    private void EquipItem(EquipItemCommand command)
    {
        if (ItemById(command.ItemId) is not { } item || !CanEquipItem(command.PlayerId, item))
        {
            return;
        }

        if (!command.Equip)
        {
            item.Equipped = false;
            return;
        }

        Character owner = CharacterById(item.Owner)!;
        Item? worn = EquippedIn(owner, _content.GetItem(item.Def).Slot);
        if (worn is not null)
        {
            worn.Equipped = false;
        }

        item.Equipped = true;
    }

    // ---------------------------------------------------------------- deeds

    /// <summary>
    /// Writes a line into the person's chronicle, dated today unless a day is given, keeping the book in day order;
    /// when it is full the earliest line goes, so a late entry about the distant past is not kept over recent ones.
    /// </summary>
    internal void Record(Character person, DeedKind kind, int subject, int day = int.MinValue)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (day == int.MinValue)
        {
            day = Day;
        }

        int at = person.Deeds.Count;
        while (at > 0 && person.Deeds[at - 1].Day > day)
        {
            at--;
        }

        person.Deeds.Insert(at, new Deed(day, kind, subject));
        AspirationDeed(person, kind);
        if (person.Deeds.Count > Character.MaxDeeds)
        {
            person.Deeds.RemoveAt(0);
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteItemHash(StateHasher hasher)
    {
        hasher.Add(_items.Count);
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            hasher.Add(item.Id);
            hasher.Add(item.Def.Value);
            hasher.Add(item.MadeDay);
            hasher.Add(item.Owner);
            hasher.Add(item.Equipped);
            hasher.Add(item.Heirloom);
            hasher.Add(item.Region);
            hasher.Add(item.Legend);
        }
    }

    private void SaveItems(SimWriter writer)
    {
        writer.WriteInt32(_items.Count);
        for (int i = 0; i < _items.Count; i++)
        {
            Item item = _items[i];
            writer.WriteInt32(item.Id);
            writer.WriteString(item.Def.Value);
            writer.WriteInt32(item.MadeDay);
            writer.WriteInt32(item.Owner);
            writer.WriteBool(item.Equipped);
            writer.WriteInt32(item.Heirloom);
            writer.WriteInt32(item.Region);
            writer.WriteInt32(item.Legend);
        }
    }

    private void LoadItems(SimReader reader)
    {
        _items.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            ContentId def = ContentId.Parse(reader.ReadString());
            int made = reader.ReadInt32();
            var item = new Item(id, def, made)
            {
                Owner = reader.ReadInt32(),
                Equipped = reader.ReadBool(),
                Heirloom = reader.ReadInt32(),
                Region = reader.ReadInt32(),
                Legend = reader.ReadInt32(),
            };
            _items.Add(item);
        }
    }
}
