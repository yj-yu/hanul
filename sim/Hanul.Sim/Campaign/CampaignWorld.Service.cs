using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Service to a court: the errands it posts (hunts, relief of its land, conquest), the merit that carries its people up
/// the ranks, and the fiefs it grants them. A mission is taken by command, judged once a day and credited the moment the
/// deed is done; merit comes from victories, errands and years and stays with the court it was earned in.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Open errands a court keeps posted at once.</summary>
    public const int MaxOpenMissions = 6;

    /// <summary>Conquests a court asks for at once.</summary>
    public const int MaxTakeMissions = 2;

    public const int HuntDays = 20;
    public const int DriveOutDays = 15;
    public const int TakeDays = 30;

    /// <summary>Days a closed mission stays on the books before it is dropped.</summary>
    public const int ClosedMissionDays = 30;

    /// <summary>A fief's holder takes the region's income divided by this.</summary>
    public const int FiefShareDivisor = 4;

    /// <summary>Hostile men on a court's land before it asks somebody to drive them out.</summary>
    public const int InvaderStrength = 10;

    /// <summary>Every this many days a general earns a point of merit and a governor two.</summary>
    public const int ServiceMeritDays = 10;

    public const int VictoryMerit = 6;
    public const int MilitiaVictoryMerit = 2;
    public const int OutlawMerit = 4;
    public const int CaptureMerit = 10;

    private readonly List<Mission> _missions = new();
    private int _nextMissionId;
    private int[]? _fiefHolders;

    /// <summary>Every mission on the books, open, taken or recently closed, in ascending id order.</summary>
    public IReadOnlyList<Mission> Missions => _missions;

    public Mission? MissionById(int id)
    {
        for (int i = 0; i < _missions.Count; i++)
        {
            if (_missions[i].Id == id)
            {
                return _missions[i];
            }

            if (_missions[i].Id > id)
            {
                break;
            }
        }

        return null;
    }

    /// <summary>The errand the person is on, or null.</summary>
    public Mission? MissionOf(int characterId)
    {
        if (characterId < 0)
        {
            return null;
        }

        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            if (mission.State == MissionState.Taken && mission.Assignee == characterId)
            {
                return mission;
            }
        }

        return null;
    }

    /// <summary>Who holds the region in fief, or null.</summary>
    public Character? FiefHolderOf(int region)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Fief == region)
            {
                return person;
            }
        }

        return null;
    }

    /// <summary>The court a person acts for: the one they serve, or the one their band is under contract to; -1 on the road.</summary>
    public int ServiceOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (person.Faction >= 0)
        {
            return person.Faction;
        }

        if (person.Post == CharacterPost.Captain && ArmyById(person.Army) is { IsAlive: true, Employer: >= 0 } band)
        {
            return band.Employer;
        }

        return -1;
    }

    /// <summary>Men of courts and bands hostile to the faction standing in the region; outlaws are a hunt's business, not an invasion.</summary>
    public int InvaderStrengthAt(int faction, int region)
    {
        int total = 0;
        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && !army.Outlaw && army.Node == region && HostileTo(army, faction))
            {
                total += army.Strength;
            }
        }

        return total;
    }

    /// <summary>
    /// Why the person cannot take the mission: "state", "side" (not the court's own, or, for a quest, a prisoner, a child,
    /// a companion or an enemy's), "self" (the person an introduction is after), "army", "men" (too few for an escort),
    /// "here" (standing at a courier's or escort's destination already), "busy"; null when they can.
    /// </summary>
    public string? TakeObstacle(Character person, Mission mission)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(mission);
        if (mission.State != MissionState.Open || (mission.Kind == MissionKind.DeliverRelief
            && (Day > mission.DueDay || ReliefCrisisOf(mission) is null)))
        {
            return "state";
        }

        bool pilgrimReferral = IsPilgrimReferral(mission);
        if (pilgrimReferral && (Day > mission.DueDay || !ReferralCourtStillOpen(mission)))
        {
            return "state";
        }

        if (mission.OfferedTo >= 0 && mission.OfferedTo != person.Id)
        {
            return "other";
        }

        if (!person.IsAlive || person.Post == CharacterPost.Prisoner || !MayCarry(person, mission))
        {
            return "side";
        }

        if (mission.Kind == MissionKind.Introduce && person.Id == mission.TargetCharacter)
        {
            return "self";
        }

        Army? army = ArmyById(person.Army);
        bool leads = army is { IsAlive: true };
        if (NeedsArmy(mission) && !leads)
        {
            return "army";
        }

        if (mission.Needs > 0 && army!.Strength < mission.Needs)
        {
            return "men";
        }

        if (mission.Kind is MissionKind.Courier or MissionKind.Escort or MissionKind.DeliverRelief
            && !pilgrimReferral && LocationOf(person) == mission.Region)
        {
            return "here";
        }

        return MissionOf(person.Id) is null ? null : "busy";
    }

    /// <summary>
    /// Whether the person may carry the errand for the court: the court's own errands only by those who act for it, a quest
    /// by anyone grown of the road or a court, except a companion (who follows) and the people of a court at war with it.
    /// </summary>
    private bool MayCarry(Character person, Mission mission)
    {
        if (!mission.Public)
        {
            return ServiceOf(person) == mission.Faction;
        }

        if (person.Post is CharacterPost.Child or CharacterPost.Companion or CharacterPost.Prisoner)
        {
            return false;
        }

        int side = ServiceOf(person);
        return side < 0 || side == mission.Faction || !AtWar(side, mission.Faction);
    }

    /// <summary>Why the court cannot grant the region to the person: "region", "seat", "held", "court", "rank", "own"; null when it can.</summary>
    public string? GrantObstacle(int faction, Character person, int region)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (!ValidFaction(faction) || region < 0 || region >= _regions.Length || _regions[region].Owner != faction)
        {
            return "region";
        }

        if (region == CapitalOf(faction))
        {
            return "seat";
        }

        if (FiefHolderOf(region) is not null)
        {
            return "held";
        }

        if (!person.IsAlive || person.Faction != faction
            || person.Post is CharacterPost.Ruler or CharacterPost.Child or CharacterPost.Drifter or CharacterPost.Captain or CharacterPost.Chief or CharacterPost.Prisoner)
        {
            return "court";
        }

        if (person.Rank < Character.FiefRank)
        {
            return "rank";
        }

        return person.Fief >= 0 ? "own" : null;
    }

    // ---------------------------------------------------------------- commands

    /// <summary>A hero acts for themselves; a court acts for its own people.</summary>
    private bool MayActFor(int playerId, Character person, int faction) =>
        HeroOf(playerId) == person.Id || (playerId == faction && person.Faction == faction);

    private void TakeMission(TakeMissionCommand command)
    {
        Character? person = CharacterById(command.CharacterId);
        Mission? mission = MissionById(command.MissionId);
        if (person is null || mission is null || !MayActFor(command.PlayerId, person, mission.Faction) || TakeObstacle(person, mission) is not null)
        {
            return;
        }

        mission.State = MissionState.Taken;
        mission.Assignee = person.Id;
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MissionTaken, mission.Region, mission.TargetArmy, -1, mission.Faction, person.Id, Value: (int)mission.Kind));
    }

    private void AbandonMission(AbandonMissionCommand command)
    {
        Character? person = CharacterById(command.CharacterId);
        Mission? mission = MissionById(command.MissionId);
        if (person is null || mission is null || mission.State != MissionState.Taken || mission.Assignee != person.Id || !MayActFor(command.PlayerId, person, mission.Faction))
        {
            return;
        }

        FailMission(mission, person, quit: true);
    }

    private void GrantFief(GrantFiefCommand command)
    {
        int f = command.PlayerId;
        Character? person = CharacterById(command.CharacterId);
        if (person is null || GrantObstacle(f, person, command.Region) is not null)
        {
            return;
        }

        Character? ruler = RulerOf(f);
        person.Fief = command.Region;
        person.Fame += 5;
        person.Loyalty = Math.Min(Character.MaxLoyalty, person.Loyalty + 20);
        if (ruler is not null && ruler.Id != person.Id)
        {
            person.ChangeRelation(ruler.Id, 15);
            ruler.ChangeRelation(person.Id, 5);
        }

        House? house = HouseOf(person);
        AddPrestige(house, 10);
        if (house is not null && house.Seat < 0)
        {
            house.Seat = command.Region;
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FiefGranted, command.Region, -1, -1, f, person.Id, ruler?.Id ?? -1));
        Record(person, DeedKind.GotFief, command.Region);
        ManorFiefGranted(command.Region);
    }

    // ---------------------------------------------------------------- merit and fiefs

    /// <summary>Merit for somebody sworn to a court; crossing a threshold raises their rank with renown, loyalty and prestige.</summary>
    internal void AddMerit(Character person, int amount)
    {
        if (amount <= 0 || !person.IsAlive || person.Faction < 0 || person.Post == CharacterPost.Ruler)
        {
            return;
        }

        int before = person.Rank;
        person.Merit += amount;
        int after = person.Rank;
        if (after <= before)
        {
            return;
        }

        person.Fame += 2 * (after - before);
        person.Loyalty = Math.Min(Character.MaxLoyalty, person.Loyalty + 5);
        AddPrestige(HouseOf(person), 3 * (after - before));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.Promoted, LocationOf(person), person.Army, -1, person.Faction, person.Id, Value: after));
        Record(person, DeedKind.RoseInRank, after);
    }

    /// <summary>Merit, rank, fief and errands all go with the court they came from.</summary>
    private void ResetService(Character person, FiefLoss loss)
    {
        DropMissions(person, blame: loss == FiefLoss.Left);
        if (person.Fief >= 0)
        {
            RevokeFief(person, loss);
        }

        person.Merit = 0;
    }

    /// <summary>Takes the person off every errand: a lapse they are blamed for, or a mishap nobody is.</summary>
    private void DropMissions(Character person, bool blame)
    {
        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            if (mission.State != MissionState.Taken || mission.Assignee != person.Id)
            {
                continue;
            }

            if (blame)
            {
                FailMission(mission, person, quit: false);
            }
            else
            {
                WithdrawMission(mission);
            }
        }
    }

    private void RevokeFief(Character holder, FiefLoss loss)
    {
        int region = holder.Fief;
        holder.Fief = -1;
        if (loss == FiefLoss.Conquered)
        {
            holder.Loyalty = Math.Max(0, holder.Loyalty - 10);
            if (RulerOf(holder.Faction) is { } ruler && ruler.Id != holder.Id)
            {
                holder.ChangeRelation(ruler.Id, -5);
            }

            Record(holder, DeedKind.LostFief, region);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FiefLost, region, -1, -1, holder.Faction, holder.Id, Value: (int)loss));
    }

    /// <summary>A dead holder's fief passes to kin who serve the same court, else back to the crown.</summary>
    private void InheritFief(Character late)
    {
        int region = late.Fief;
        if (region < 0)
        {
            return;
        }

        late.Fief = -1;
        Character? heir = FiefHeir(late);
        if (heir is null || _regions[region].Owner != late.Faction)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.FiefLost, region, -1, -1, late.Faction, late.Id, Value: (int)FiefLoss.Died));
            return;
        }

        heir.Fief = region;
        heir.Fame += 3;
        AddPrestige(HouseOf(heir), 3);
        Record(heir, DeedKind.InheritedFief, region);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.FiefInherited, region, -1, -1, late.Faction, heir.Id, late.Id));
        HouseInheritance(heir, late.Faction, region);
    }

    /// <summary>The named heir of the house, else the eldest child, else the spouse, when they serve the same court and hold no fief.</summary>
    private Character? FiefHeir(Character late)
    {
        bool Fits(Character? p) =>
            p is not null && p.IsAlive && p.Id != late.Id && p.Faction == late.Faction && p.Fief < 0
            && p.Post is not (CharacterPost.Child or CharacterPost.Drifter or CharacterPost.Captain or CharacterPost.Chief or CharacterPost.Ruler);

        House? house = HouseOf(late);
        Character? named = house is null ? null : CharacterById(house.Heir);
        if (Fits(named))
        {
            return named;
        }

        Character? eldest = null;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if ((person.Father == late.Id || person.Mother == late.Id) && Fits(person) && (eldest is null || person.BirthDay < eldest.BirthDay))
            {
                eldest = person;
            }
        }

        if (eldest is not null)
        {
            return eldest;
        }

        Character? spouse = CharacterById(late.Spouse);
        return Fits(spouse) ? spouse : null;
    }

    /// <summary>Fills <paramref name="holders"/> with the id of each region's fief holder, or -1.</summary>
    private void IndexFiefs(int[] holders)
    {
        Array.Fill(holders, -1);
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Fief >= 0 && person.Fief < holders.Length && holders[person.Fief] < 0)
            {
                holders[person.Fief] = person.Id;
            }
        }
    }

    // ---------------------------------------------------------------- the missions themselves

    private bool Targeted(int faction, int armyId)
    {
        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            if (!mission.Closed && mission.Faction == faction && mission.TargetArmy == armyId)
            {
                return true;
            }
        }

        return false;
    }

    private bool Posted(int faction, MissionKind kind, int region)
    {
        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            if (!mission.Closed && mission.Faction == faction && mission.Kind == kind && mission.Region == region)
            {
                return true;
            }
        }

        return false;
    }

    private bool BordersOn(int region, int faction)
    {
        int[] links = _links[region];
        for (int i = 0; i < links.Length; i++)
        {
            if (_regions[links[i]].Owner == faction)
            {
                return true;
            }
        }

        return false;
    }

    private void Post(Mission mission)
    {
        _missions.Add(mission);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MissionPosted, mission.Region, mission.TargetArmy, -1, mission.Faction, mission.OfferedTo, mission.TargetCharacter, Value: (int)mission.Kind, Amount: mission.RewardSilver));
    }

    /// <summary>
    /// The court's errands for the day: a hunt for every outlaw band on its land, relief for every region invaders stand
    /// in, and up to two conquests of enemy regions on its border, the richest first.
    /// </summary>
    private void PostMissions(int f)
    {
        if (RulerOf(f) is null)
        {
            return;
        }

        int open = 0;
        int takes = 0;
        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            if (mission.Closed || mission.Faction != f)
            {
                continue;
            }

            if (mission.State == MissionState.Open)
            {
                open++;
            }

            if (mission.Kind == MissionKind.TakeRegion)
            {
                takes++;
            }
        }

        for (int i = 0; i < _armies.Count && open < MaxOpenMissions; i++)
        {
            Army band = _armies[i];
            if (band.IsAlive && band.Outlaw && band.Node >= 0 && _regions[band.Node].Owner == f && !Targeted(f, band.Id))
            {
                // A named chief is worth more to the court than their men: half their name in silver and a little more renown.
                int head = (CharacterById(band.General)?.Fame ?? 0) / 2;
                Post(new Mission(_nextMissionId++, MissionKind.HuntOutlaws, f, band.Node, band.Id, Day, Day + HuntDays, 8 + band.Strength / 4 + head, head > 0 ? 4 : 3, 10));
                open++;
            }
        }

        for (int r = 0; r < _regions.Length && open < MaxOpenMissions; r++)
        {
            if (_regions[r].Owner != f || Posted(f, MissionKind.DriveOut, r))
            {
                continue;
            }

            int invaders = InvaderStrengthAt(f, r);
            if (invaders >= InvaderStrength)
            {
                Post(new Mission(_nextMissionId++, MissionKind.DriveOut, f, r, -1, Day, Day + DriveOutDays, 15 + invaders / 4, 4, 12));
                open++;
            }
        }

        while (takes < MaxTakeMissions && open < MaxOpenMissions && AtWarWithAnyone(f))
        {
            int best = -1;
            for (int r = 0; r < _regions.Length; r++)
            {
                int owner = _regions[r].Owner;
                if (owner < 0 || owner == f || !AtWar(f, owner) || Posted(f, MissionKind.TakeRegion, r) || !BordersOn(r, f))
                {
                    continue;
                }

                if (best < 0 || _regionData[r].Food > _regionData[best].Food)
                {
                    best = r;
                }
            }

            if (best < 0)
            {
                break;
            }

            Post(new Mission(_nextMissionId++, MissionKind.TakeRegion, f, best, -1, Day, Day + TakeDays, 30 + _regionData[best].Food / 10, 6, 20));
            takes++;
            open++;
        }
    }

    internal void CompleteMission(Mission mission, Character person, bool forgoReward = false)
    {
        int f = mission.Faction;
        int pay = forgoReward ? 0 : Math.Min(mission.RewardSilver, _factions[f].Silver);
        _factions[f].Silver -= pay;
        person.Silver += pay;
        person.Fame += mission.RewardFame;
        GrantQuestPrize(mission, person);
        if (person.Faction == f)
        {
            person.Loyalty = Math.Min(Character.MaxLoyalty, person.Loyalty + 3);
            AddMerit(person, mission.Merit);
        }

        if (RulerOf(f) is { } ruler && ruler.Id != person.Id)
        {
            person.ChangeRelation(ruler.Id, 6);
            ruler.ChangeRelation(person.Id, 6);
        }

        AddPrestige(HouseOf(person), 2);
        Record(person, DeedKind.DidMission, mission.Region);
        mission.State = MissionState.Done;
        mission.ClosedDay = Day;
        FinishReliefAim(mission);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MissionDone, mission.Region, mission.TargetArmy, -1, f, person.Id, mission.TargetCharacter, Value: (int)mission.Kind, Amount: pay));
        OfferFollowUps(mission, person);
    }

    private void FailMission(Mission mission, Character? person, bool quit)
    {
        int f = mission.Faction;
        if (person is not null && person.IsAlive)
        {
            person.Fame = Math.Max(0, person.Fame - (quit ? 1 : 2));
            if (RulerOf(f) is { } ruler && ruler.Id != person.Id)
            {
                person.ChangeRelation(ruler.Id, quit ? -3 : -6);
                ruler.ChangeRelation(person.Id, quit ? -3 : -6);
            }

            Record(person, DeedKind.FailedMission, mission.Region);
        }

        mission.State = MissionState.Failed;
        mission.ClosedDay = Day;
        FinishReliefAim(mission);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MissionFailed, mission.Region, mission.TargetArmy, -1, f, person?.Id ?? -1, mission.TargetCharacter, Value: (int)mission.Kind, Amount: quit ? 1 : 0));
    }

    private void WithdrawLostWrit(Mission mission, QuestDef quest)
    {
        WithdrawMission(mission);
        int recipient = mission.Assignee >= 0 ? mission.Assignee : mission.OfferedTo;
        if (quest.DestinationLostLore is { } lore && CharacterById(recipient) is { IsAlive: true } person)
        {
            HearTale(person, lore, mission.Region);
        }
    }

    private void WithdrawMission(Mission mission)
    {
        mission.State = MissionState.Withdrawn;
        mission.ClosedDay = Day;
        FinishReliefAim(mission);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.MissionWithdrawn, mission.Region, mission.TargetArmy, -1, mission.Faction, mission.Assignee, mission.TargetCharacter, Value: (int)mission.Kind));
    }

    /// <summary>
    /// Once a day: whether each errand still stands, is done (relief, when the assignee stands in a region no invader is
    /// left in) or has lapsed. Hunts and conquests are credited the moment they happen, so here they can only go stale.
    /// </summary>
    private void JudgeMission(Mission mission)
    {
        if (mission.Closed)
        {
            return;
        }

        int f = mission.Faction;
        if (mission.Kind == MissionKind.Courier && QuestOf(mission) is { DestinationTollWrit: true } writ)
        {
            if (Day > mission.DueDay)
            {
                if (mission.State == MissionState.Taken)
                {
                    FailMission(mission, CharacterById(mission.Assignee), quit: false);
                }
                else
                {
                    WithdrawMission(mission);
                }

                return;
            }

            if (_regions[mission.Region].Owner != f)
            {
                WithdrawLostWrit(mission, writ);
                return;
            }
        }

        bool pilgrimReferral = IsPilgrimReferral(mission);
        if (!ValidFaction(f) || (pilgrimReferral && !ReferralCourtStillOpen(mission)))
        {
            WithdrawMission(mission);
            return;
        }

        Character? who = null;
        if (mission.State == MissionState.Taken)
        {
            who = CharacterById(mission.Assignee);
            if (who is null || !who.IsAlive)
            {
                WithdrawMission(mission);
                return;
            }

            if (who.Post == CharacterPost.Prisoner || !MayCarry(who, mission))
            {
                FailMission(mission, who, quit: false);
                return;
            }

            if (NeedsArmy(mission) && ArmyById(who.Army) is not { IsAlive: true })
            {
                if (mission.Public)
                {
                    // The party they were to bring through is lost with the men.
                    FailMission(mission, who, quit: false);
                }
                else
                {
                    // Reassigned or dismounted by the court itself: nobody is blamed.
                    WithdrawMission(mission);
                }

                return;
            }
        }

        if (who is null && mission.OfferedTo >= 0 && CharacterById(mission.OfferedTo) is not { IsAlive: true })
        {
            // The one it was offered to is gone; the court does not open it to the road.
            WithdrawMission(mission);
            return;
        }

        switch (mission.Kind)
        {
            case MissionKind.HuntOutlaws:
            {
                Army? target = ArmyById(mission.TargetArmy);
                if (target is null || !target.IsAlive)
                {
                    WithdrawMission(mission);
                    return;
                }

                if (target.Node >= 0)
                {
                    mission.Region = target.Node;
                }

                break;
            }

            case MissionKind.DriveOut:
            {
                if (_regions[mission.Region].Owner != f)
                {
                    if (who is not null)
                    {
                        FailMission(mission, who, quit: false);
                    }
                    else
                    {
                        WithdrawMission(mission);
                    }

                    return;
                }

                if (InvaderStrengthAt(f, mission.Region) == 0)
                {
                    if (who is not null && ArmyById(who.Army) is { } army && army.Node == mission.Region)
                    {
                        CompleteMission(mission, who);
                    }
                    else
                    {
                        WithdrawMission(mission);
                    }

                    return;
                }

                break;
            }

            case MissionKind.Courier:
            {
                if (who is not null && LastReachedRegion(who) == mission.Region && (!pilgrimReferral
                    || (Day <= mission.DueDay && LifeStateObstacle(who) is (null or "busy"))))
                {
                    CompleteMission(mission, who);
                    return;
                }

                if (_regions[mission.Region].Owner != f && QuestOf(mission)?.ForeignDestination != true)
                {
                    // Unless the story calls for a cross-border delivery, the errand stands only on the court's land.
                    WithdrawMission(mission);
                    return;
                }

                break;
            }

            case MissionKind.Escort:
            {
                if (who is not null && ArmyById(who.Army) is { IsAlive: true } band && band.Node == mission.Region && band.Strength >= mission.Needs)
                {
                    CompleteMission(mission, who);
                    return;
                }

                if (_regions[mission.Region].Owner != f)
                {
                    WithdrawMission(mission);
                    return;
                }

                break;
            }

            case MissionKind.DeliverRelief:
                if (JudgeReliefDelivery(mission, who))
                {
                    return;
                }

                break;

            case MissionKind.Introduce:
            {
                Character? target = CharacterById(mission.TargetCharacter);
                if (target is null || !target.IsAlive || IsHero(target.Id) || target.Post is not (CharacterPost.Drifter or CharacterPost.Companion))
                {
                    // Dead, taken in elsewhere or gone their own way: the court looks no further.
                    WithdrawMission(mission);
                    return;
                }

                if (who is not null && target.Post == CharacterPost.Companion && target.Follows == who.Id && LastReachedRegion(who) == CapitalOf(f))
                {
                    IntroduceToCourt(target, who, f);
                    CompleteMission(mission, who);
                    return;
                }

                int at = LocationOf(target);
                if (at >= 0)
                {
                    mission.Region = at;
                }

                break;
            }

            default:
            {
                int owner = _regions[mission.Region].Owner;
                if (owner == f || owner < 0 || !AtWar(f, owner))
                {
                    WithdrawMission(mission);
                    return;
                }

                break;
            }
        }

        if (Day > mission.DueDay)
        {
            if (who is not null)
            {
                FailMission(mission, who, quit: false);
            }
            else
            {
                WithdrawMission(mission);
            }
        }
    }

    /// <summary>Once a day, after the roads: courts post their errands, every errand is judged, and years of service count.</summary>
    private void ServiceDaily()
    {
        // The courts only post during this pass. Judging can change people's
        // posts and equipment, so follow-ups must find their own candidates.
        var introductions = new List<int>?[QuestDefs.Count];
        for (int f = 0; f < _factions.Length; f++)
        {
            PostMissions(f);
            PostQuests(f, introductions);
            PostReliefDelivery(f);
        }

        for (int i = 0; i < _missions.Count; i++)
        {
            JudgeMission(_missions[i]);
        }

        for (int i = _missions.Count - 1; i >= 0; i--)
        {
            if (_missions[i].Closed && Day - _missions[i].ClosedDay > ClosedMissionDays)
            {
                _missions.RemoveAt(i);
            }
        }

        if (Day > 0 && Day % ServiceMeritDays == 0)
        {
            for (int i = 0; i < _people.Count; i++)
            {
                Character person = _people[i];
                if (person.IsAlive && person.Faction >= 0)
                {
                    if (person.Post == CharacterPost.General)
                    {
                        AddMerit(person, 1);
                    }
                    else if (person.Post == CharacterPost.Governor)
                    {
                        AddMerit(person, 2);
                    }
                }
            }
        }
    }

    /// <summary>The outlaws of a hunt are gone: whoever was sent and did it is credited, anyone else sent is let off; a court's general earns merit either way.</summary>
    /// <summary>A band that leaves the outlaw life is nobody's quarry any more: every hunt after it is withdrawn.</summary>
    private void OnOutlawsPardoned(Army band)
    {
        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            if (!mission.Closed && mission.Kind == MissionKind.HuntOutlaws && mission.TargetArmy == band.Id)
            {
                WithdrawMission(mission);
            }
        }
    }

    private void OnOutlawsScattered(Army outlaws, Army victor, Character? general)
    {
        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            if (mission.Closed || mission.Kind != MissionKind.HuntOutlaws || mission.TargetArmy != outlaws.Id)
            {
                continue;
            }

            if (mission.State == MissionState.Taken && general is not null && mission.Assignee == general.Id && ServiceOf(general) == mission.Faction)
            {
                CompleteMission(mission, general);
            }
            else
            {
                WithdrawMission(mission);
            }
        }

        if (general is not null && general.IsAlive && general.Faction >= 0 && general.Faction == SideOf(victor))
        {
            AddMerit(general, OutlawMerit);
        }
    }

    /// <summary>
    /// A region changed hands: its fief returns to the crown of the loser, the captor's conquest errands are credited to
    /// whoever stood there, the loser's relief errands for it have failed, and the generals who took it earn merit.
    /// </summary>
    private void OnRegionCapturedForService(int region, int captor, int previous)
    {
        Character? holder = FiefHolderOf(region);
        if (holder is not null && holder.Faction != captor)
        {
            RevokeFief(holder, FiefLoss.Conquered);
        }

        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            if (mission.Closed || mission.Region != region)
            {
                continue;
            }

            if (mission.Kind == MissionKind.TakeRegion && mission.Faction == captor)
            {
                Character? who = mission.State == MissionState.Taken ? CharacterById(mission.Assignee) : null;
                if (who is not null && who.IsAlive && ServiceOf(who) == captor && ArmyById(who.Army) is { IsAlive: true } army && army.Node == region)
                {
                    CompleteMission(mission, who);
                }
                else
                {
                    WithdrawMission(mission);
                }
            }
            else if (mission.Faction == previous && Day <= mission.DueDay && QuestOf(mission) is { DestinationTollWrit: true } writ)
            {
                WithdrawLostWrit(mission, writ);
            }
            else if (mission.Faction == previous && IsPilgrimReferral(mission))
            {
                WithdrawMission(mission);
            }
            else if (mission.Kind == MissionKind.DriveOut && mission.Faction == previous)
            {
                if (mission.State == MissionState.Taken)
                {
                    FailMission(mission, CharacterById(mission.Assignee), quit: false);
                }
                else
                {
                    WithdrawMission(mission);
                }
            }
        }

        for (int i = 0; i < _armies.Count; i++)
        {
            Army army = _armies[i];
            if (army.IsAlive && army.Node == region && army.General >= 0 && SideOf(army) == captor)
            {
                Character general = _people[army.General];
                if (general.Faction == captor)
                {
                    AddMerit(general, CaptureMerit);
                    Record(general, DeedKind.TookRegion, region);
                }
            }
        }
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteServiceHash(StateHasher hasher)
    {
        hasher.Add(_missions.Count);
        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            hasher.Add(mission.Id);
            hasher.Add((int)mission.Kind);
            hasher.Add((int)mission.State);
            hasher.Add(mission.Faction);
            hasher.Add(mission.Region);
            hasher.Add(mission.TargetArmy);
            hasher.Add(mission.Assignee);
            hasher.Add(mission.IssuedDay);
            hasher.Add(mission.DueDay);
            hasher.Add(mission.ClosedDay);
            hasher.Add(mission.RewardSilver);
            hasher.Add(mission.RewardFame);
            hasher.Add(mission.Merit);
            hasher.Add(mission.TargetCharacter);
            hasher.Add(mission.Needs);
            hasher.Add(mission.Public);
            hasher.Add(mission.OfferedTo);
            hasher.Add((mission.Quest ?? mission.ReliefCrisis)?.Value ?? string.Empty);
        }

        hasher.Add(_nextMissionId);
    }

    private void SaveService(SimWriter writer)
    {
        writer.WriteInt32(_missions.Count);
        for (int i = 0; i < _missions.Count; i++)
        {
            Mission mission = _missions[i];
            writer.WriteInt32(mission.Id);
            writer.WriteInt32((int)mission.Kind);
            writer.WriteInt32((int)mission.State);
            writer.WriteInt32(mission.Faction);
            writer.WriteInt32(mission.Region);
            writer.WriteInt32(mission.TargetArmy);
            writer.WriteInt32(mission.Assignee);
            writer.WriteInt32(mission.IssuedDay);
            writer.WriteInt32(mission.DueDay);
            writer.WriteInt32(mission.ClosedDay);
            writer.WriteInt32(mission.RewardSilver);
            writer.WriteInt32(mission.RewardFame);
            writer.WriteInt32(mission.Merit);
            writer.WriteInt32(mission.TargetCharacter);
            writer.WriteInt32(mission.Needs);
            writer.WriteBool(mission.Public);
            writer.WriteInt32(mission.OfferedTo);
            writer.WriteString((mission.Quest ?? mission.ReliefCrisis)?.Value ?? string.Empty);
        }

        writer.WriteInt32(_nextMissionId);
    }

    private void LoadService(SimReader reader)
    {
        _missions.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int id = reader.ReadInt32();
            var kind = (MissionKind)reader.ReadInt32();
            var state = (MissionState)reader.ReadInt32();
            int faction = reader.ReadInt32();
            int region = reader.ReadInt32();
            int target = reader.ReadInt32();
            int assignee = reader.ReadInt32();
            int issued = reader.ReadInt32();
            int due = reader.ReadInt32();
            int closed = reader.ReadInt32();
            int silver = reader.ReadInt32();
            int fame = reader.ReadInt32();
            int merit = reader.ReadInt32();
            int targetCharacter = reader.ReadInt32();
            int needs = reader.ReadInt32();
            bool isPublic = reader.ReadBool();
            int offeredTo = reader.ReadInt32();
            string context = reader.ReadString();
            ContentId? content = context.Length == 0 ? null : ContentId.Parse(context);
            // The same snapshot field is the quest definition for authored quests or the crisis for a relief delivery.
            bool relief = kind == MissionKind.DeliverRelief;
            _missions.Add(new Mission(id, kind, faction, region, target, issued, due, silver, fame, merit,
                relief ? null : content, targetCharacter, needs, isPublic, offeredTo, relief ? content : null)
            {
                State = state,
                Assignee = assignee,
                ClosedDay = closed,
            });
        }

        _nextMissionId = reader.ReadInt32();
    }
}
