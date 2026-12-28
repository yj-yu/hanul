using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The town as the hero's hub: what the doors of the office and the barracks do. A part of the day can be done at
/// once from its door, and a sworn hero can take the field at the head of one of the court's armies standing in town,
/// or hand it back.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Merit a hero needs to take an army from the general who leads it (none for an army with no general).</summary>
    public const int FieldMerit = 20;

    // On the paused opening frame the player's ClaimHeroCommand is still queued.
    // Only the door preview can look ahead. Applying a command always requires a claimed hero.
    private bool CanUseHub(Character person, bool pendingClaim) =>
        IsHero(person.Id) || (pendingClaim && Tick == 0 && CharacterById(person.Id) == person);

    /// <summary>Why the hero cannot do this part of the day right now, or null.</summary>
    public string? ActNowObstacle(Character person, AgendaSlot slot, bool pendingClaim = false)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (slot.Kind == AgendaKind.None)
        {
            return "other";
        }

        if (!CanUseHub(person, pendingClaim))
        {
            return "self";
        }

        if (LifeOf(person.Id) is { } life && life.BusyUntil > Tick)
        {
            return "busy";
        }

        return AgendaObstacle(person, slot);
    }

    /// <summary>Why the hero cannot lead this army out now, or null: sworn to its court, standing with it at home, and outranking its general.</summary>
    public string? TakeFieldObstacle(Character person, Army army, bool pendingClaim = false)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(army);
        string? state = LifeStateObstacle(person);
        if (state is not null)
        {
            return state;
        }

        if (!CanUseHub(person, pendingClaim))
        {
            return "self";
        }

        if (person.Army >= 0)
        {
            return "army";
        }

        if (!army.IsAlive || army.Militia || army.Free || person.Faction < 0 || army.Faction != person.Faction)
        {
            return "court";
        }

        if (person.Governs >= 0 && person.Post != CharacterPost.Ruler)
        {
            return "post";
        }

        if (army.Node < 0 || army.State != ArmyState.Idle || _regions[army.Node].Owner != army.Faction)
        {
            return "busy";
        }

        if (LocationOf(person) != army.Node)
        {
            return "place";
        }

        if (CharacterById(army.General) is { IsAlive: true } general && person.Post != CharacterPost.Ruler)
        {
            if (IsHero(general.Id) || general.Post == CharacterPost.Ruler)
            {
                return "busy";
            }

            if (person.Merit < Math.Max(FieldMerit, general.Merit))
            {
                return "merit";
            }
        }

        return null;
    }

    /// <summary>The court's armies standing in the region, in id order: the barracks muster.</summary>
    public List<Army> MusterAt(int region, int faction)
    {
        var list = new List<Army>();
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && !army.Militia && !army.Free && army.Faction == faction && army.Node == region)
            {
                list.Add(army);
            }
        }

        return list;
    }

    private void ActNow(ActNowCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || ActNowObstacle(hero, command.Slot) is not null)
        {
            return;
        }

        HeroAgenda agenda = Agenda(hero);
        switch (command.Slot.Kind)
        {
            case AgendaKind.Activity:
                if (command.Slot.Activity is not { } id || !_content.TryGetActivity(id, out ActivityDef? def))
                {
                    return;
                }

                PerformActivity(hero, def!);
                break;
            case AgendaKind.Serve:
                AttendCourt(hero, agenda);
                break;
            case AgendaKind.Visit:
                CallOnSomebody(hero, agenda);
                break;
            case AgendaKind.Rest:
                TakeRest(hero);
                break;
            default:
                return;
        }

        agenda.Done++;
    }

    private void TakeField(TakeFieldCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        Army? army = ArmyById(command.ArmyId);
        if (hero is null || army is null || TakeFieldObstacle(hero, army) is not null)
        {
            return;
        }

        if (CharacterById(army.General) is { IsAlive: true } previous)
        {
            previous.Army = -1;
            previous.Region = army.Node;
            if (previous.Post == CharacterPost.General)
            {
                previous.Post = CharacterPost.Courtier;
            }
        }

        hero.Army = army.Id;
        hero.Region = -1;
        army.General = hero.Id;
        if (hero.Post is not (CharacterPost.Ruler or CharacterPost.Captain))
        {
            hero.Post = CharacterPost.General;
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CharacterAppointed, army.Node, army.Id, -1, army.Faction, hero.Id));
        Record(hero, DeedKind.Appointed, army.Id);
    }

    private void StandDown(StandDownCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !hero.IsAlive || ArmyById(hero.Army) is not { IsAlive: true } army || army.General != hero.Id
            || army.Node < 0 || army.State == ArmyState.InBattle || army.Free || army.Faction != hero.Faction)
        {
            return;
        }

        army.General = -1;
        hero.Army = -1;
        hero.Region = army.Node;
        if (hero.Post == CharacterPost.General)
        {
            hero.Post = CharacterPost.Courtier;
        }
    }
}
