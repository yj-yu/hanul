using System.Collections.Generic;
using System.Linq;
using System.Text;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The run's side of the event window and the artifacts: which event waits for the player, the words of an event
/// (people, artifact and particles filled in), how an answer is summed up before it is chosen, what came of a test of
/// skill, the names and histories of artifacts, and the commands to commission and name them.
/// </summary>
public partial class CampaignRun
{
    private readonly Dictionary<int, bool> _outcomes = new();
    private readonly Dictionary<int, CampaignEvent> _houseOutcomes = new();

    /// <summary>The event that waits for the player's answer: the hero's own, or the ruler's when the player holds a court.</summary>
    public PendingCourtEvent? PlayerPendingEvent()
    {
        if (HeroMode)
        {
            return HeroPendingEvent();
        }

        Character? ruler = World.RulerOf(PlayerFaction);
        if (ruler is null)
        {
            return null;
        }

        foreach (PendingCourtEvent pending in World.PendingCourtEvents)
        {
            if (pending.Subject == ruler.Id && pending.Court == PlayerFaction)
            {
                return pending;
            }
        }

        return null;
    }

    internal NextUpCourtEvent? RecommendedCourtEvent(PendingCourtEvent? pending)
    {
        if (pending is null || Schemer is not { IsAlive: true } actor
            || World.CharacterById(pending.Subject) is not { IsAlive: true } subject)
            return null;

        return NextUpCourtEvent.Resolve(pending, actor.Id, PlayerId, ViewFaction, RulesCourt, World.Day,
            subjectAlive: true, subjectIsHero: World.IsHero(subject.Id), subjectIsRuler: subject.Post == CharacterPost.Ruler,
            knownEvent: World.Content.TryGetCourtEvent(pending.EventId, out _));
    }

    /// <summary>What came of the test in the pending event's answer: true passed, false failed, null when there was none (yet).</summary>
    public bool? OutcomeOf(int pendingId) => _outcomes.TryGetValue(pendingId, out bool passed) ? passed : null;

    internal CampaignEvent? HouseOutcomeOf(int pendingId) => _houseOutcomes.GetValueOrDefault(pendingId);

    private void NoteOutcome(CampaignEvent e)
    {
        if (e.Kind == CampaignEventKind.CourtEventOutcome)
        {
            _outcomes[e.Amount] = e.Value == 1;
            if (_outcomes.Count > 64)
            {
                _outcomes.Remove(_outcomes.Keys.Min());
            }
        }
        if (e.HouseEcho is { CourtEvent: >= 0 } meeting)
        {
            _houseOutcomes[meeting.CourtEvent] = e;
            if (_houseOutcomes.Count > 64)
                _houseOutcomes.Remove(_houseOutcomes.Keys.Min());
        }
    }

    /// <summary>Fills an event's words: {subject}, {other}, {artifact} with Korean particles written {subject:이} and the like.</summary>
    public string EventWords(string template, PendingCourtEvent pending)
    {
        Item? item = World.CourtEventDefs.FirstOrDefault(d => d.Id == pending.EventId) is { Artifact: true } ? World.EventItemOf(pending) : null;
        return SoulText.Fill(template, key => key switch
        {
            "subject" => PersonName(pending.Subject),
            "other" => PersonName(pending.Other),
            "home" => World.DisplacementOriginOf(pending) is >= 0 and var home ? RegionName(home) : Loc.T("고향"),
            "road_destination" => World.RoadDirectionsReunionDestination(pending.Subject, pending.Other, pending.Day) is int destination
                ? RegionName(destination) : Loc.T("그곳"),
            "fallen" when World.HouseConnectionForMeeting(pending.Id) is { Memorial: { } memorial } => PersonName(memorial.Fallen),
            "memorial_place" when World.HouseConnectionForMeeting(pending.Id) is { Memorial: { } memorial } => RegionName(memorial.Region),
            "artifact" => item is null ? Loc.T("가보") : ArtifactName(item),
            _ => null,
        });
    }

    /// <summary>The artifact's name as people say it: its title if it earned one, else the name of its kind.</summary>
    public string ArtifactName(Item item)
    {
        string kind = World.ItemDefOf(item).Names.Local();
        if (item.Title < 0 && World.AgeRelicOf(item) is { } past)
        {
            // A relic of a past age keeps the name its own age gave it until this one gives it another.
            return past.Relic.Names.Local();
        }

        return item.Title >= 0 && item.Title < World.RelicTitles.Count ? ArtifactTitle(item) : kind;
    }

    /// <summary>The artifact's title with its place, maker, house or holder filled in.</summary>
    public string ArtifactTitle(Item item)
    {
        if (item.Title < 0 || item.Title >= World.RelicTitles.Count)
        {
            return string.Empty;
        }

        RelicTitleDef def = World.RelicTitles[item.Title];
        return SoulText.Fill(def.Names.Local(), key => key switch
        {
            "region" => RegionName(item.TitleSubject),
            "maker" => PersonName(item.TitleSubject),
            "holder" => PersonName(item.TitleSubject),
            "house" => World.HouseById(item.TitleSubject)?.Shown() ?? Loc.T("옛 가문"),
            _ => null,
        });
    }

    /// <summary>The words of a fame stage.</summary>
    public static string StageName(int stage) => stage switch
    {
        3 => Loc.T("전설의"),
        2 => Loc.T("칭송받는"),
        1 => Loc.T("이름난"),
        _ => Loc.T("무명의"),
    };

    /// <summary>One line of an artifact's history.</summary>
    public string MarkLine(ItemMark mark)
    {
        string when = Loc.F("{0}일", mark.Day);
        string what = mark.Kind switch
        {
            ItemMarkKind.Made => mark.Subject >= 0 ? Loc.F("{0}의 손에서 세상에 나왔다", PersonName(mark.Subject)) : Loc.T("세상에 나왔다"),
            ItemMarkKind.Crafted or ItemMarkKind.LocalCraft => mark.Subject >= 0 ? Loc.F("{0}의 공방에서 태어났다", PersonName(mark.Subject)) : Loc.T("이름난 장인의 공방에서 태어났다"),
            ItemMarkKind.Held => Loc.F("{0}의 손에 들어갔다", PersonName(mark.Subject)),
            ItemMarkKind.Victory => Loc.F("{0} 싸움에서 이겼다", RegionName(mark.Subject)),
            ItemMarkKind.Rose => Loc.F("{0} 물건이 되었다", StageName(mark.Subject)),
            ItemMarkKind.Named => mark.Subject >= 0 && mark.Subject < World.RelicTitles.Count ? Loc.T("이름을 얻었다") : Loc.T("이름을 얻었다"),
            ItemMarkKind.Lost => Loc.F("{0}에서 잃어버렸다", RegionName(mark.Subject)),
            ItemMarkKind.Honoured => Loc.F("{0} 기렸다", PeopleText.Subject(PersonName(mark.Subject))),
            ItemMarkKind.Stolen => Loc.F("{0}에게서 도둑맞았다", PersonName(mark.Subject)),
            ItemMarkKind.Recovered => Loc.F("{0}의 손에 되돌아왔다", PersonName(mark.Subject)),
            ItemMarkKind.FromPastAge => Loc.F("{0}의 유물이 돌아왔다", Story.AgeText.AgeName(mark.Subject)),
            _ => string.Empty,
        };
        return $"{when}  {what}";
    }

    private string HousePactWords(PendingCourtEvent pending)
    {
        string terms = World.Content.GetCourtEvent(pending.EventId).Other == "house_pact_review"
            ? Loc.T("합의하면 지금 약속이 끝나는 날부터 4년 더 서로 돕는다.")
            : Loc.T("성사되면 4년 동안 서로 돕는다");
        if (World.CharacterById(pending.Subject) is not { } subject || World.CharacterById(pending.Other) is not { } recipient
            || World.RememberedHouseSupport(recipient, subject) is not { } support)
            return terms;

        if (support.Receiver != recipient.Id)
            return terms.TrimEnd('.') + ". " + Loc.F("상대의 집안에는 {0} {1}에게 은을 건넨 이야기가 전해 내려온다.",
                PeopleText.Subject(PersonName(support.Giver)), PersonName(support.Receiver));

        return terms.TrimEnd('.') + ". " + Loc.F("상대는 {0} {1}에게 은을 건넨 일을 기억한다.",
            PeopleText.Subject(PersonName(support.Giver)), PersonName(support.Receiver));
    }

    internal static bool IsMediationOption(CourtEventOption option) =>
        option.Effects.Any(effect => effect.Kind == CourtEffectKind.HouseMediation);

    internal HouseMediatorOffer? EventMediator(PendingCourtEvent pending, CourtEventDef def) =>
        def.Options.Any(IsMediationOption) ? World.QuoteHouseMediator(pending) : null;

    internal string CourtOptionName(CourtEventOption option, HouseMediatorOffer? mediator) =>
        IsMediationOption(option) && mediator is { } offer
            ? Loc.F("{0}에게 중재를 청한다", PersonName(offer.Person.Id)) : option.Names.Local();

    internal static string HouseMediatorStandingText(HouseMediatorStanding standing) => standing switch
    {
        HouseMediatorStanding.MutualTrust => Loc.T("양쪽의 신뢰"),
        HouseMediatorStanding.LocalOffice => Loc.T("고을의 관원"),
        _ => Loc.T("식견 있는 주민"),
    };

    /// <summary>The short words of one effect, as the event window shows it under an answer ("금고 −60").</summary>
    public string EffectWords(CourtEffect effect, PendingCourtEvent pending)
    {
        string n = effect.Amount > 0 ? $"+{effect.Amount}" : effect.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture).Replace("-", "−");
        string other = PersonName(pending.Other);
        return effect.Kind switch
        {
            CourtEffectKind.Stress => effect.Amount < 0 ? Loc.F("근심 {0}", n) : Loc.F("근심 {0}", n),
            CourtEffectKind.Silver => Loc.F("은 {0}", n),
            CourtEffectKind.PayRoadMealForward when World.RoadMealToPayForward(pending) is { } meal =>
                Loc.F("{0}의 밥값으로 {1}의 은 {2}푼을 쓴다", PersonName(meal.Guest), PersonName(meal.Payer), meal.Silver),
            CourtEffectKind.ShareRoadMealForward when World.RoadMealToPayForward(pending, fromSatchel: true) is { } shared =>
                Loc.F("{0}에게 가져온 {1} 한 몫을 내준다", PersonName(shared.Guest), World.CommodityList[shared.Commodity].Names.Local()),
            CourtEffectKind.ReceiveOtherSilver => Loc.F("{0}에게서 은을 받는다", other),
            CourtEffectKind.MarkPublicWell => Loc.T("다녀온 곳의 우물가에서 두 시간씩 쉴 수 있다"),
            CourtEffectKind.ArrangeTeaRest => Loc.T("이 장터의 찻집에서 한 시간 쉬며 근심을 덜 수 있다"),
            CourtEffectKind.ArrangeRoadRestFollowUp when World.RoadRestStopForFollowUp(pending) is { } stop =>
                Loc.F("{0}의 {1}. {2}", RegionName(stop.Region), LifeText.RoadRestStopName(stop.Kind),
                    LifeText.RoadRestArrangementText((RoadRestArrangement)effect.Amount)),
            CourtEffectKind.ShareMarketShift when Content.TryGetActivity(CampaignWorld.MarketShiftActivity, out var work) && work is not null
                => Loc.F("{0}시간 장터 일, 각자 은 {1}푼", work.Hours, CampaignWorld.MarketShiftWage),
            CourtEffectKind.HousePact => HousePactWords(pending),
            CourtEffectKind.HouseAid or CourtEffectKind.HouseRepayment => Loc.F("보낼 은은 최대 {0}푼", effect.Amount),
            CourtEffectKind.HouseReconciliation when World.Content.GetCourtEvent(pending.EventId).Other == "house_truce_review"
                => Loc.T("합의하면 원한이 끝난다. 지켜 온 휴전이 화해에 도움이 된다."),
            CourtEffectKind.HouseTruce when World.Content.GetCourtEvent(pending.EventId).Other == "house_truce_review"
                => Loc.T("합의하면 지금 휴전이 끝나는 날부터 1년 더 이어진다."),
            CourtEffectKind.HouseReconciliation when World.HouseReconciliationSupport(pending) is { Available: true } trust
                => Loc.F("합의하면 원한이 끝난다. 지난 중재를 맡은 {0}도 이 고을에 있다.", PersonName(trust.Mediator)),
            CourtEffectKind.HouseReconciliation when World.HouseReconciliationSupport(pending) is { } remembered
                => remembered.Inherited
                    ? Loc.T("합의하면 원한이 끝난다. 두 집안에 전해진 중재 이야기가 화해에 도움이 된다.")
                    : Loc.T("합의하면 원한이 끝난다. 두 사람은 지난 중재를 기억한다."),
            CourtEffectKind.HouseReconciliation => Loc.T("서로 동의하면 가문의 원한이 끝난다"),
            CourtEffectKind.HouseTruce => Loc.T("서로 동의하면 1년간 보복과 집안의 혼담 반대가 멎는다"),
            CourtEffectKind.HouseMemorial => Loc.T("동의하면 빠진 이름을 함께 부른다. 그 일로 생긴 원한이 풀린다."),
            CourtEffectKind.HouseMediation => Loc.T("서로의 말을 듣고 원한을 누그러뜨린다. 다음 회담이 앞당겨진다."),
            CourtEffectKind.HouseRetaliation => Loc.T("공개 결투를 청한다. 상대가 거절해도 원한은 깊어진다."),
            CourtEffectKind.Treasury => Loc.F("금고 {0}", n),
            CourtEffectKind.Prestige => Loc.F("가문 위세 {0}", n),
            CourtEffectKind.Fame => Loc.F("명성 {0}", n),
            CourtEffectKind.Loyalty => Loc.F("충성 {0}", n),
            CourtEffectKind.RelationOther => Loc.F("{0}의 호감 {1}", other, n),
            CourtEffectKind.RelationRuler => Loc.F("군주의 호감 {0}", n),
            CourtEffectKind.Ability => Loc.F("{0} {1}", AbilityWord(effect.Ability), n),
            CourtEffectKind.Cure => Loc.T("병이 낫는다"),
            CourtEffectKind.CourtLoyalty => Loc.F("궁정 충성 {0}", n),
            CourtEffectKind.ArtifactRenown => Loc.F("보물 명성 {0}", n),
            CourtEffectKind.ArtifactTitle => Loc.T("보물이 이름을 얻는다"),
            CourtEffectKind.Commission => effect.Amount switch
            {
                >= 2 => Loc.F("{0}에게 걸작을 맡긴다", other),
                1 => Loc.F("{0}에게 작품을 맡긴다", other),
                _ => Loc.F("{0}에게 소품을 맡긴다", other),
            },
            CourtEffectKind.ArtifactGive => Loc.F("보물을 {0}에게 넘긴다", other),
            CourtEffectKind.ArtifactLose => Loc.T("보물을 잃는다"),
            CourtEffectKind.ArtifactRecover => Loc.T("잃었던 보물을 되찾는다"),
            _ => string.Empty,
        };
    }

    private static string AbilityWord(string? ability) => ability?.ToLowerInvariant() switch
    {
        "valour" => Loc.T("무용"),
        "wisdom" => Loc.T("지략"),
        "command" => Loc.T("통솔"),
        "governance" => Loc.T("정치"),
        _ => Loc.T("매력"),
    };

    internal string HouseDiscussionWait(int reopen) => Loc.F("회담을 다시 열려면 {0}일을 기다려야 한다.", reopen - World.Day);

    internal string? HousePersonalOptionHint(PendingCourtEvent pending, CourtEffectKind kind)
    {
        if (kind is not (CourtEffectKind.HouseReconciliation or CourtEffectKind.HouseTruce)
            || World.HouseMealPrecedent(pending).HasValue)
            return null;

        if (World.HouseLessonPrecedent(pending, kind) is { } lesson)
            return lesson.Response == ChildhoodResponse.HearThem
                ? Loc.F("{0} 어릴 적 들은 화해 이야기를 꺼낸다.", PeopleText.Subject(PersonName(lesson.Child)))
                : Loc.F("{0} 어릴 적 적어 둔 약속을 꺼낸다.", PeopleText.Subject(PersonName(lesson.Child)));

        return World.HouseWeddingPrecedent(pending) is { } marriage
            ? Loc.F("{0} {1} 협상을 지지한다.", PeopleText.With(PersonName(marriage.First)), PeopleText.Subject(PersonName(marriage.Second)))
            : null;
    }

    /// <summary>The effects of a list in one line ("금고 −60, 가문 위세 +6").</summary>
    public string EffectsLine(IReadOnlyList<CourtEffect> effects, PendingCourtEvent pending)
    {
        if (effects.Count == 0)
        {
            string? topic = World.Content.GetCourtEvent(pending.EventId).Other;
            if (topic == "house_truce_review")
                return Loc.T("지금 휴전은 예정된 날에 끝난다.");
            if (topic == "house_pact_review")
                return Loc.T("지금 협력 약속은 예정된 날에 끝난다.");
            if (World.HouseConnectionForMeeting(pending.Id) is { } tie && World.HouseDiscussionResume(tie) is > 0 and var reopen)
                return HouseDiscussionWait(reopen);
        }

        var line = new StringBuilder();
        foreach (CourtEffect effect in effects)
        {
            string words = EffectWords(effect, pending);
            if (effect.Kind is CourtEffectKind.HouseReconciliation or CourtEffectKind.HouseTruce
                && World.HousePeacePrecedent(pending) is { } peace)
            {
                words = words.TrimEnd('.') + ". " + Loc.F("두 집안은 {0}에서 맺은 예전 화해를 기억한다.", RegionName(peace.Region));
            }
            if (effect.Kind is CourtEffectKind.HouseReconciliation or CourtEffectKind.HouseTruce)
            {
                if (World.HouseMealPrecedent(pending) is { } support)
                    words += " " + (support.Kin >= 0
                        ? Loc.F("{0} {1}에서 함께 나눈 식사를 떠올리며 협상을 지지한다.",
                            PeopleText.Subject(PersonName(support.Kin)), RegionName(support.Meal.Region))
                        : Loc.F("두 사람은 {0}에서 함께 밥을 먹던 일도 기억한다.", RegionName(support.Meal.Region)));
                else if (World.HouseLessonPrecedent(pending, effect.Kind) is { } lesson)
                    words += " " + (lesson.Response == ChildhoodResponse.HearThem
                        ? Loc.F("{0} 어릴 적 {1}에게서 들은 두 집안의 이야기를 꺼내 서로의 말을 듣자고 한다.",
                            PeopleText.Subject(PersonName(lesson.Child)), PersonName(lesson.Teacher))
                        : Loc.F("{0} 어릴 적 {1} 함께 적어 둔 약속을 꺼내 휴전 조건을 짚는다.",
                            PeopleText.Subject(PersonName(lesson.Child)), PeopleText.With(PersonName(lesson.Teacher))));
                else if (World.HouseWeddingPrecedent(pending) is { } marriage)
                    words += " " + Loc.F("{0} {1} 예전 화해 덕에 혼인할 수 있었다며 이 제안을 지지한다.",
                        PeopleText.With(PersonName(marriage.First)), PeopleText.Subject(PersonName(marriage.Second)));
            }
            if (words.Length == 0)
            {
                continue;
            }

            if (line.Length > 0)
            {
                line.Append(", ");
            }

            line.Append(words);
        }

        return line.ToString();
    }

    /// <summary>The test of an answer in words ("지략 판정 62%"), or empty with none.</summary>
    public string CheckWords(CourtEventOption option, Character subject)
    {
        if (option.Check is not { } check)
        {
            return string.Empty;
        }

        return Loc.F("{0} 판정 {1}%", AbilityWord(check.Ability), World.CheckOdds(option, subject));
    }

    /// <summary>The traits of the subject that lean towards (positive) or against (negative) an answer, in words.</summary>
    public string NatureWords(CourtEventOption option, Character subject)
    {
        var words = new List<string>();
        foreach (KeyValuePair<string, int> lean in option.Traits)
        {
            if (lean.Value > 0 && System.Enum.TryParse(lean.Key, ignoreCase: true, out CharacterTrait trait) && subject.HasTrait(trait))
            {
                words.Add("★" + PeopleText.Trait(trait));
            }
        }

        foreach (string against in option.Against)
        {
            if (System.Enum.TryParse(against, ignoreCase: true, out CharacterTrait trait) && subject.HasTrait(trait))
            {
                words.Add("✕" + PeopleText.Trait(trait));
            }
        }

        return string.Join(" ", words);
    }

    // ---------------------------------------------------------------- commands

    /// <summary>The patron the player speaks for: the hero, or the ruler of the court.</summary>
    public Character? Patron => HeroMode ? Hero : World.RulerOf(PlayerFaction);

    public void Commission(int craft, int artisan, int funds) =>
        _simulation.Submit(new CommissionArtifactCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, Craft = craft, Artisan = artisan, Funds = funds });

    public void NameArtifact(int itemId) =>
        _simulation.Submit(new NameArtifactCommand { Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++, ItemId = itemId });
}
