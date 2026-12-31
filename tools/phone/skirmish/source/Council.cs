using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

internal record FaceView(int Culture, int Tile, bool Female, int Dye);
internal record NationView(int Id, int Culture, string Name, int Seat, int Strength, int Relation, int Opinion,
    int WarScore, int Goal, int Truce, int Fatigue, int Tribute, string Ruler, FaceView? Face);
internal record AccountView(int Income, int Upkeep, int Wages, int Last, bool Unpaid, int Wealth, int Needed, int Order,
    int OrderGoal, int Wonder, int WonderGoal, int Learning, int Rate, int Cost, int Slots, int Laws);
internal record DraftView(string Given, string Family, int Age, bool Female, int[] Stats, int First, int Second, int Tile,
    int[] Base, int[] Genes)
{
    public HeroSetup ToHero(ContentId culture)
    {
        if (Given is null || Family is null || Stats is not { Length: 5 } || Genes is not { Length: Looks.GeneCount }
            || Tile is < 0 or > 7 || First is < 0 or >= 12 || Second is < 0 or >= 12)
        {
            throw new InvalidDataException("Malformed officer.");
        }
        var alleles = Genes.ToArray();
        alleles[(int)LookGene.Face] = Tile;
        return new HeroSetup
        {
            Culture = culture, GivenName = Given.Trim(), FamilyName = Family.Trim(), Sex = Female ? Sex.Female : Sex.Male,
            Age = Age, Abilities = Stats, TraitA = (CharacterTrait)First, TraitB = (CharacterTrait)Second, Looks = alleles,
        };
    }
}
internal record OfficerCard(int Id, string Name, FaceView? Face, int Age, int[] Stats, int First, int Second,
    int Loyalty, int Post, int Army, int Governor, int Here, int Won, int Battles, int Rank, int Stress,
    int Price, int Chance, int Wait, int Follows, bool Joins, bool General, bool Manage, int[]? Combat, int Trust);
internal record Discovery(int Id, int Branch, int Level, string Name, string Detail, int Cost, bool Known,
    bool Current, bool Allowed, string[] Needs, string Effects);
internal record Decree(int Id, string Name, string Detail, int Daily, bool Active, bool Allowed, int Wait, string Requires, int Cooldown, string Effects);
internal record ChoiceView(string Name, string Detail, int[] Impact, bool Allowed, int Chance, bool Rebels);
internal record MatterView(int Id, string Name, string Detail, int Region, int Due, ChoiceView[] Choices);
internal record OfferView(int Id, int From, int To, int Kind, int Silver, int Due, bool Allowed, string Subject);
internal record Embassy(int Id, int[] Allowed, bool AcceptPeace, bool AcceptPaidPeace, bool AcceptPact);
internal record CourtView(OfficerCard[] People, Discovery[] Study, Decree[] Laws, MatterView[] Matters,
    OfferView[] Offers, Embassy[] Envoys, int[] TaxEffect, int[] TaxOrder);

internal static partial class Program
{
    [JSExport]
    public static string Draft(int culture, int style, int seed)
    {
        _data ??= Catalogue();
        ContentId id = ContentId.Parse("core:culture/" + Nations[culture]);
        var stat = BattleSetup.GeneralStatsOf(_data,id);
        HeroSetup hero = CommanderDraft.Roll(_data.GetCulture(id), (Ability)style, (ulong)seed);
        var view = new DraftView(hero.GivenName, hero.FamilyName, hero.Age, hero.Sex==Sex.Female,
            hero.Abilities.ToArray(), (int)hero.TraitA, (int)hero.TraitB, hero.Looks![(int)LookGene.Face] % 8,
            [stat.Hp,stat.Attack,stat.Defense], hero.Looks!.ToArray());
        return JsonSerializer.Serialize(view,ViewJson.Default.DraftView);
    }

    private static readonly string[] Grounds = ["평야","강가","해안","숲","구릉","산악","초원","사막","밀림"];
    private static string Effects(IReadOnlyList<RealmModifier> effects) => string.Join(" · ",effects.Select(e=>
    {
        string subject=(e.Seat?"수도 ":"")+(e.Terrain is { } t ? Grounds[(int)t]+" ":"");
        string stat=e.Stat switch
        {
            RealmStat.Income=>"수입", RealmStat.Silver=>"은화", RealmStat.Order=>"목표 치안",
            RealmStat.Growth=>"개발", RealmStat.Learning=>"학문", RealmStat.Recruits=>"징병",
            RealmStat.Food=>"식량", RealmStat.Walls=>"성벽", RealmStat.EdictSlots=>"칙령 한도",
            RealmStat.Slots=>"건물 한도", RealmStat.Rest=>"사기 회복", RealmStat.BuildCost=>"공사비 할인",
            RealmStat.Authority=>"권위", RealmStat.Council=>"대신 업무", RealmStat.Reform=>"개혁 속도",
            RealmStat.ForeignOrder=>"타문화 치안", RealmStat.Sprawl=>"행정 한도", RealmStat.Commerce=>"교역",
            RealmStat.Hoarding=>"곡물 사재기", RealmStat.Conversion=>"개종", RealmStat.Piety=>"신앙",
            RealmStat.Tolerance=>"종교 불만 완화", RealmStat.Acceptance=>"문화 수용", _=>e.Stat.ToString(),
        };
        string unit=e.Stat is RealmStat.Income or RealmStat.Recruits or RealmStat.Food or RealmStat.BuildCost
            or RealmStat.Council or RealmStat.Reform or RealmStat.Commerce or RealmStat.Hoarding
            or RealmStat.Tolerance or RealmStat.Acceptance ? "%" : "";
        return subject+stat+" "+(e.Value>0?"+":"")+e.Value+unit;
    }));

    private static int Art(ContentId id) => Array.IndexOf(Nations,id.Name);

    private static FaceView? Face(Character? p)
    {
        if (p is null || Art(p.Culture) < 0) return null;
        int age = Land.AgeOf(p);
        bool female = p.Sex == Sex.Female;
        int band = (female ? 3 : 0) + (age < 35 ? 0 : age < 50 ? 1 : 2);
        int tile = band * 8 + p.Looks.Shown(LookGene.Face) % 8;
        int dye = (p.Looks.Shown(LookGene.Hair) + p.Looks.Hidden(LookGene.Trinket) + 3 * p.Looks.Shown(LookGene.Face)) % 4;
        return new FaceView(Art(p.Culture), tile, female, dye);
    }

    private static NationView Nation(int i)
    {
        var w = Land;
        int f = _ruler;
        var person = w.RulerOf(i);
        return new NationView(i, Art(w.Factions[i].Culture), w.Factions[i].Names.Ko, w.CapitalOf(i), w.Strength(i),
            i==f ? -1 : (int)w.StanceOf(f,i), i==f ? 100 : w.OpinionOf(i,f), i==f ? 0 : w.WarScoreOf(f,i),
            i==f ? -1 : w.WarGoalOf(f,i), i==f ? 0 : Math.Max(0,w.TruceUntil(f,i)-w.Day),
            w.WearinessOf(i), i==f ? 0 : w.TributeAsked(f,i), person?.Name ?? "", Face(person));
    }

    private static AccountView Ledger(TownView[] towns)
    {
        var w = Land;
        int f = _ruler;
        FactionRealm r = w.RealmOfFaction(f);
        return new AccountView(towns.Where(t=>t.Owner==f).Sum(t=>t.Income), w.RealmUpkeep(f), w.WagesOf(f),
            r.LastIncome - r.LastUpkeep - r.LastWages, r.Unpaid, w.ProsperityOf(f), w.ProsperityTarget,
            w.AverageOrder(f), w.Victory.ProsperityOrder, r.WonderDay<0 ? -1 : w.Day-r.WonderDay, w.WonderDaysNeeded(f),
            r.Learning,w.LearningPerDay(f),r.Researching<0 ? 0 : w.DoctrineList[r.Researching].Cost,
            w.EdictSlotsOf(f),r.Edicts.Count);
    }

    private static bool OwnForce(Army? a) => a is {IsAlive:true,Militia:false} && a.Faction==_ruler;
    private static bool OwnRegion(int r) => (uint)r < Land.RegionCount && Land.Regions[r].Owner==_ruler;
    private static bool CanMarch(int id, int destination, int via = -1) =>
        Land.ArmyById(id) is { } a && OwnForce(a) && !a.Delegated && Land.PlanMarch(a,destination,via) != null;

    [JSExport]
    public static string Routes(int id)
    {
        if (Land.ArmyById(id) is not { } a || !OwnForce(a)) return "[]";
        return JsonSerializer.Serialize(Land.MarchOptions(a).ToArray(),ViewJson.Default.MarchBriefingArray);
    }

    private static bool Nearby(Character person) =>
        person.IsAlive && person.Post == CharacterPost.Drifter && person.Faction < 0 &&
        person.Region >= 0 && person.TravelTo < 0 && !Land.IsHero(person.Id) &&
        (OwnRegion(person.Region) || Land.FactionArmyAt(person.Region,_ruler));

    private static int Refusal(Character person) => Math.Max(0,CampaignWorld.RefusalDays - (Land.Day - person.LastApproach));

    private static OfficerCard Person(Character p, Army? army, int region)
    {
        var w=Land;
        int f=_ruler;
        bool away = p.Faction != f;
        bool free = !away && p.Army < 0 && !w.IsOfficer(p);
        bool lead = free && army != null && w.CanAppoint(f,p,CharacterPost.General,army.Id);
        bool govern = free && OwnRegion(region) && w.CanAppoint(f,p,CharacterPost.Governor,region);
        GeneralStats? stats = army != null && (lead || p.Id == army.General) ? w.PreviewCommand(army,p) : null;
        return new OfficerCard(p.Id,p.Name,Face(p),w.AgeOf(p),[p.Valour,p.Wisdom,p.Command,p.Governance,p.Charm],
            (int)p.TraitA,(int)p.TraitB,p.Loyalty,(int)p.Post,p.Army,p.Governs,w.LocationOf(p),p.Victories,
            p.Battles,p.Rank,p.Stress,away ? CampaignWorld.RecruitCost(p) : 0,away ? w.RecruitChance(f,p) : 0,
            away ? Refusal(p) : 0,w.OfficerArmyOf(p)?.Id ?? -1,army!=null && w.OfficerObstacle(army,p)==null,lead,govern,
            stats==null ? null : [stats.Hp,stats.Attack,stats.Defense],
            army==null ? 0 : w.AssessFieldCommand(army,p).Total);
    }

    private static MatterView Matter(PendingAffair a)
    {
        var d=Land.AffairList[a.Affair];
        ChoiceView Choice(AffairOption pick)
        {
            var e=pick.Effect;
            return new ChoiceView(pick.Names.Ko,pick.Description?.Ko ?? "",
                [e.Silver,e.Order,e.RealmOrder,e.Development,e.Learning,e.Recruits,e.Food,e.Prestige,e.Weariness,e.Authority,e.Piety],
                Land.CanAfford(_ruler,pick),e.Chance,e.Rebels);
        }
        return new MatterView(a.Id,d.Names.Ko,d.Description.Ko,a.Region,a.DueDay,d.Options.Select(Choice).ToArray());
    }

    private static Embassy Envoy(int target)
    {
        var w = Land;
        var options = Enum.GetValues<DiplomaticAction>().Where(x=>x!=DiplomaticAction.Ransom
            && w.CanSendDiplomaticAction(_ruler,target,x)).ToArray();
        bool Likely(DiplomaticAction x, int silver = 0) => options.Contains(x) &&
            w.WouldAccept(new DiplomaticOffer(-1,_ruler,target,x,silver,-1,w.Day,w.Day+1));
        return new Embassy(target,options.Select(x=>(int)x).ToArray(),Likely(DiplomaticAction.OfferPeace),
            Likely(DiplomaticAction.OfferPeace,100),Likely(DiplomaticAction.ProposeAlliance));
    }

    [JSExport]
    public static string Council(int id, int town)
    {
        var w=Land;
        int f=_ruler;
        var army = w.ArmyById(id);
        if(!OwnForce(army))army=null;
        var realm=w.RealmOfFaction(f);
        bool Here(ContentId? c) => c==null || c==w.Factions[f].Culture;
        var people = w.People.Where(p=>p.IsAlive && (p.Faction==f && p.IsAdultAt(w.Day,w.DaysPerYear) || Nearby(p)))
            .Select(p=>Person(p,army,town)).ToArray();
        var learning = w.DoctrineList.Select((d,i)=>(d,i)).Where(x=>Here(x.d.Culture)).Select(x=>
            new Discovery(x.i,(int)x.d.Branch,x.d.Tier,x.d.Names.Ko,x.d.Description?.Ko ?? "",x.d.Cost,
                realm.Known[x.i],realm.Researching==x.i,w.CanResearch(f,x.i),
                x.d.Requires.Select(w.DoctrineIndexOf).Where(n=>!realm.Known[n]).Select(n=>w.DoctrineList[n].Names.Ko).ToArray(), Effects(x.d.Effects))).ToArray();
        var edicts = w.EdictList.Select((e,i)=>(e,i)).Where(x=>Here(x.e.Culture)).Select(x=>
            new Decree(x.i,x.e.Names.Ko,x.e.Description?.Ko ?? "",x.e.Upkeep,realm.Edicts.Contains(x.i),w.CanEnact(f,x.i),
                Math.Max(0,realm.EdictReadyDay[x.i]-w.Day),
                x.e.Doctrine is { } need && w.DoctrineIndexOf(need) is int n && !realm.Known[n] ? w.DoctrineList[n].Names.Ko : "",
                x.e.Cooldown, Effects(x.e.Effects))).ToArray();
        var offers=w.Offers.Where(o=>o.From==f || o.To==f).Select(o=>new OfferView(o.Id,o.From,o.To,(int)o.Action,
            o.Silver,o.ExpiresDay,w.CanAcceptDiplomaticOffer(o),o.Action == DiplomaticAction.Ransom ?
            w.CharacterById(o.Character)?.Name ?? "" : o.Action==DiplomaticAction.DemandCession && (uint)o.Character<w.RegionCount ?
            w.RegionData(o.Character).Names.Ko : "")).ToArray();
        var envoys=Enumerable.Range(0,w.Factions.Count).Where(x=>x!=f).Select(Envoy).ToArray();
        var taxes=Enum.GetValues<TaxLevel>();
        var view=new CourtView(people,learning,edicts,w.PendingAffairs.Where(a=>a.Faction==f).Select(Matter).ToArray(),
            offers,envoys,taxes.Select(CampaignWorld.TaxIncomePercent).ToArray(),taxes.Select(CampaignWorld.TaxOrder).ToArray());
        return JsonSerializer.Serialize(view,ViewJson.Default.CourtView);
    }

    private static SimCommand? StrategyOrder(string kind,int a,int b,bool town,bool army)
    {
        var w=Land;
        int t=w.Tick, f=_ruler;
        var realm=w.RealmOfFaction(f);
        var person=w.CharacterById(b);
        var force=army?w.ArmyById(a):null;
        bool free=person is {IsAlive:true,Army:<0} && person.Faction==f && !w.IsOfficer(person);
        bool owned=person is {IsAlive:true} && person.Faction==f;
        switch(kind)
        {
            case "hire" when person!=null && Nearby(person) && Refusal(person)==0
                && w.Factions[f].Silver>=CampaignWorld.RecruitCost(person):
                return new RecruitCharacterCommand {Tick=t,PlayerId=f,Sequence=_id++,CharacterId=b};
            case "lead" when free && army && w.CanAppoint(f,person!,CharacterPost.General,a):
                return new AppointCommand {Tick=t,PlayerId=f,Sequence=_id++,CharacterId=b,Post=CharacterPost.General,Target=a};
            case "govern" when free && town && w.CanAppoint(f,person!,CharacterPost.Governor,a):
                return new AppointCommand {Tick=t,PlayerId=f,Sequence=_id++,CharacterId=b,Post=CharacterPost.Governor,Target=a};
            case "enlist" when owned && army && w.OfficerObstacle(force!,person!)==null:
            case "dismiss" when owned && army && w.OfficerArmyOf(person!)?.Id==a:
                return new CallOfficerCommand {Tick=t,PlayerId=f,Sequence=_id++,ArmyId=a,CharacterId=b,Dismiss=kind=="dismiss"};
            case "hurry" when town && w.CanHurry(f,a):
                return new HurryBuildCommand {Tick=t,PlayerId=f,Sequence=_id++,Region=a};
            case "cancel" when town && w.RealmOf(a).Project>=0:
                return new CancelBuildCommand {Tick=t,PlayerId=f,Sequence=_id++,Region=a};
            case "study" when w.CanResearch(f,a) && a!=realm.Researching:
                return new ResearchCommand {Tick=t,PlayerId=f,Sequence=_id++,Doctrine=w.DoctrineList[a].Id};
            case "enact" when w.CanEnact(f,a):
            case "repeal" when realm.Edicts.Contains(a):
                return new EdictCommand {Tick=t,PlayerId=f,Sequence=_id++,Edict=w.EdictList[a].Id,Enact=kind=="enact"};
            case "answer":
                var issue=w.PendingAffairs.FirstOrDefault(i=>i.Id==a && i.Faction==f);
                if(issue==null)return null;
                var choices=w.AffairList[issue.Affair].Options;
                if((uint)b>=choices.Count || !w.CanAfford(f,choices[b]))return null;
                return new AnswerAffairCommand {Tick=t,PlayerId=f,Sequence=_id++,AffairId=a,Option=b};
            case "accept":
            case "reject":
                if(w.OfferById(a) is not { } offer || offer.To!=f || kind=="accept"&&!w.CanAcceptDiplomaticOffer(offer))return null;
                return new AnswerOfferCommand {Tick=t,PlayerId=f,Sequence=_id++,OfferId=a,Accept=kind=="accept"};
            case "peacePaid":
            case "envoy":
                if(b is <0 or >7 || b==(int)DiplomaticAction.Ransom || (uint)a>=w.Factions.Count || a==f)return null;
                var option=(DiplomaticAction)b;
                if(!w.CanSendDiplomaticAction(f,a,option))return null;
                if(kind=="peacePaid" && option!=DiplomaticAction.OfferPeace)return null;
                int gift=kind=="peacePaid" ? 100 : option==DiplomaticAction.SendGift ? 50 : 0;
                if(w.Factions[f].Silver<gift)return null;
                return new DiplomacyCommand {Tick=t,PlayerId=f,Sequence=_id++,Target=a,Action=option,Silver=gift};
            default: return null;
        }
    }
}
