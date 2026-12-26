using System.Text;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>Words for people's own minds: their aims, memories, bonds and opinions, and the talk and rumours of the roads.</summary>
public static class SoulText
{
    internal static string PledgeAppeal(CampaignRun run, PledgeOffer offer, bool refuses)
    {
        if (run.World.CharacterById(offer.Witness) is not { } witness)
            return Loc.T("병사들이 장수의 한마디를 기다립니다.");
        if (refuses)
            return Loc.T("“지난번에도 제가 도장을 찍었지요. 이번엔 사람부터 살려 오세요.”");
        if (run.World.RememberedPledge(witness.Id, offer.Commander) is { Kind: MemoryKind.WitnessedBattlePledgeKept } memory)
            return Loc.F("“{0}에서 하신 말씀, 지키셨지요. 이번에도 믿겠습니다.”", run.RegionName(memory.Region));
        AiPersonality nature = run.World.PersonalityOf(witness);
        return nature.Boldness > nature.Compassion && !witness.HasTrait(CharacterTrait.Kind)
            ? Loc.T("“여기서 물러서면 다음은 우리 집입니다. 이긴다고 써 주세요.”")
            : Loc.T("“출정할 때 이름을 하나씩 적었어요. 돌아올 때도 제가 셀 겁니다.”");
    }

    internal static string? PledgeGreeting(CampaignRun run, int speaker, int listener)
    {
        if (run.World.RememberedPledge(speaker, listener) is not { } memory)
            return null;
        string where = run.RegionName(memory.Region);
        bool kept = memory.Kind == MemoryKind.WitnessedBattlePledgeKept;
        // Two oaths can fall on the same day. Only a meal after the latest one belongs to its story.
        if (run.World.SoulOf(speaker) is { } soul)
        {
            for (int i = soul.Memories.Count - 1; i >= 0 && soul.Memories[i] != memory; i--)
            {
                Memory meal = soul.Memories[i];
                if (meal.Other != listener || meal.Region != memory.Region)
                    continue;
                if (meal.Kind == MemoryKind.WitnessedKitchenWounded)
                    return kept
                        ? Loc.F("{0}에서 다친 병사가 죽 한 술을 뜨고는 어머니도 꼭 이렇게 끓이셨다더군요.", where)
                        : Loc.F("약속을 어긴 일도, {0}에서 다친 이들에게 죽을 끓여 주신 일도 기억해요.", where);
                if (meal.Kind == MemoryKind.WitnessedKitchenVillage)
                    return kept
                        ? Loc.F("{0}에서 군량을 나누시던 날, 집집마다 밥 짓는 연기가 올랐지요.", where)
                        : Loc.F("약속을 어기신 건 아직 서운해요. 그래도 그날 {0} 사람들 밥은 챙겨 주셨지요.", where);
            }
        }
        return (kept, (BattlePledge)memory.Value) switch
        {
            (true, BattlePledge.Homecoming) => Loc.F("돌아오는 길이 길었지요. {0}에서 돌아온 병사들이 집집마다 문을 두드리던 소리가 아직도 들려요.", where),
            (false, BattlePledge.Homecoming) => Loc.F("{0}에서 안 돌아온 이름들, 제가 아직도 갖고 있어요. 다음엔 누구 말을 믿어야 하죠?", where),
            (true, _) => Loc.F("{0}에서 이겼다는 소식에 제가 제일 먼저 종을 쳤어요. 제 도장이 찍힌 군령장이었잖아요.", where),
            _ => Loc.F("{0}에서 이기겠다고 하셨을 때, 그 말을 사람들에게 전한 건 저였어요.", where),
        };
    }

    public static string MarketReliefGreeting(Memory memory, int listener) => (memory.Kind, memory.Other == listener) switch
    {
        (MemoryKind.WitnessedSponsoredRelief, true) => Loc.T("보내 주신 수레가 들어오고 나서야 장터에 곡식 사러 나온 사람이 다시 보였어요. 잊지 않고 있습니다."),
        (MemoryKind.WitnessedSponsoredRelief, false) => Loc.T("누군가 먼 고을에서 식량 수레를 보내 줬어요. 그날부터 장터에 다시 사람이 모였지요."),
        (MemoryKind.WitnessedEscortedRelief, true) => Loc.T("그날 수레 옆에서 성문을 들어오시던 모습이 아직 선해요. 덕분에 그날 저녁은 다들 밥을 지었지요."),
        (MemoryKind.WitnessedEscortedRelief, false) => Loc.T("그 험한 길을 누가 지켜 준 덕에 식량 수레가 여기까지 왔어요. 성문에서들 한참 기다렸지요."),
        (_, true) => Loc.T("그때 보태 주신 식량 덕에 장터가 한숨 돌렸어요."),
        _ => Loc.T("길손이 식량을 보태 줘 한동안 장터에 먹을 것이 돌았어요."),
    };

    /// <summary>Fills a rumour or talk line: {a}, {b}, {region}, {faction}, with Korean particles written {a:이} and the like.</summary>
    public static string Fill(string template, string a, string b, string region, string faction) =>
        Fill(template, key => key switch
        {
            "a" => a,
            "b" => b,
            "region" => region,
            "faction" => faction,
            _ => null,
        });

    /// <summary>Fills a line's {word} placeholders from the lookup (unknown words are kept as written), with Korean particles written {word:이} and the like.</summary>
    public static string Fill(string template, Func<string, string?> lookup)
    {
        var text = new StringBuilder(template.Length + 32);
        int i = 0;
        while (i < template.Length)
        {
            int open = template.IndexOf('{', i);
            if (open < 0)
            {
                text.Append(template, i, template.Length - i);
                break;
            }

            int close = template.IndexOf('}', open);
            if (close < 0)
            {
                text.Append(template, i, template.Length - i);
                break;
            }

            text.Append(template, i, open - i);
            string token = template.Substring(open + 1, close - open - 1);
            string[] parts = token.Split(':');
            string word = lookup(parts[0]) ?? token;
            text.Append(word);
            if (parts.Length > 1 && !Loc.IsEnglish)
            {
                text.Append(Particle(word, parts[1]));
            }

            i = close + 1;
        }

        return text.ToString();
    }

    private static string Particle(string word, string written) => written switch
    {
        "이" or "가" => PeopleText.Josa(word, "이", "가"),
        "을" or "를" => PeopleText.Josa(word, "을", "를"),
        "와" or "과" => PeopleText.Josa(word, "과", "와"),
        "은" or "는" => PeopleText.Josa(word, "은", "는"),
        "으로" or "로" => EndsInRieul(word) ? "로" : PeopleText.Josa(word, "으로", "로"),
        _ => written,
    };

    private static bool EndsInRieul(string word)
    {
        if (string.IsNullOrEmpty(word))
        {
            return false;
        }

        char last = word[^1];
        return last is >= '가' and <= '힣' && (last - 0xAC00) % 28 == 8;
    }

    /// <summary>A rumour as someone at the inn would tell it.</summary>
    public static string Rumour(CampaignRun run, Rumour rumour)
    {
        CampaignWorld world = run.World;
        string a = rumour.Subject >= 0 ? run.PersonName(rumour.Subject) : Loc.T("누군가");
        string b = rumour.Other >= 0 ? run.PersonName(rumour.Other) : Loc.T("누군가");
        string region = run.RegionName(rumour.Region);
        if (rumour.Line >= 0 && rumour.Line < world.RumourLines.Count && world.RumourLines[rumour.Line].Kind == rumour.Kind)
        {
            return Fill(world.RumourLines[rumour.Line].Text.Local(), a, b, region, run.FactionName(rumour.Faction));
        }

        return rumour.Kind switch
        {
            RumourKind.ReliefDelivered => Loc.F("{0} {1}에 구호 물자를 가져왔다더라.", PeopleText.Subject(a), region),
            RumourKind.SharedMemorial => Loc.F("{0}에서 {1} 양쪽 전몰자의 이름을 불렀다더라.", region, PeopleText.Subject(a)),
            _ => Kind(rumour.Kind),
        };
    }

    /// <summary>
    /// A rumour as it is told in the region: the line, then what the tellers have added by the time it got there (the
    /// farther from where it started, the wilder).
    /// </summary>
    public static string RumourAt(CampaignRun run, Rumour rumour, int region)
    {
        string line = Rumour(run, rumour);
        string twist = Twist(run.World, rumour, region);
        return twist.Length == 0 ? line : line + " " + twist;
    }

    /// <summary>The teller's addition for a rumour in the region, or empty when it is told as it happened.</summary>
    public static string Twist(CampaignWorld world, Rumour rumour, int region)
    {
        int level = region < 0 ? 0 : world.TwistAt(rumour, region);
        if (level <= 0)
        {
            return string.Empty;
        }

        int tone = CampaignWorld.RumourTone(rumour.Kind);
        TwistTone want = tone > 0 ? TwistTone.Good : tone < 0 ? TwistTone.Bad : TwistTone.Any;
        var fits = new List<RumourTwistDef>();
        foreach (RumourTwistDef twist in world.RumourTwists)
        {
            if (twist.Level == level && (twist.Tone == TwistTone.Any || twist.Tone == want))
            {
                fits.Add(twist);
            }
        }

        return fits.Count == 0 ? string.Empty : fits[(rumour.Id * 7 + region) % fits.Count].Text.Local();
    }

    /// <summary>The lines of a talk, each "name: words".</summary>
    public static List<string> Talk(CampaignRun run, Conversation talk)
    {
        var lines = new List<string>();
        CampaignWorld world = run.World;
        if (talk.Talk < 0 || talk.Talk >= world.TalkList.Count)
        {
            return lines;
        }

        string a = run.PersonName(talk.A);
        string b = run.PersonName(talk.B);
        string region = run.RegionName(talk.Region);
        foreach (TalkLine line in world.TalkList[talk.Talk].Lines)
        {
            string who = line.Speaker == "a" ? a : b;
            lines.Add($"{who}: “{Fill(line.Text.Local(), a, b, region, string.Empty)}”");
        }

        return lines;
    }

    public static string? HouseSupportGreeting(CampaignRun run, Character speaker, Character listener)
    {
        if (run.World.RememberedHouseSupport(speaker, listener) is { } received)
        {
            string giver = PeopleText.Subject(run.PersonName(received.Giver));
            string receiver = PeopleText.Subject(run.PersonName(received.Receiver));
            return (received.Receiver == speaker.Id, received.Giver == listener.Id) switch
            {
                (true, true) => Loc.T("그때 은을 보태 주신 덕에 한숨 돌렸어요. 고마웠습니다."),
                (false, true) => Loc.F("집에서 들었어요. {0} 힘들 때 은을 보태 주셨다지요.", receiver),
                (true, false) => Loc.F("제 형편이 어려웠을 때 {0} 은을 보태 주셨어요. 아직도 그날을 기억합니다.", giver),
                _ => Loc.F("우리 집에 전해 오는 이야기예요. {0} 힘들 때 {1} 은을 보태 주셨대요.", receiver, giver),
            };
        }

        if (run.World.RememberedHouseSupport(listener, speaker) is { } given
            && given.Giver == speaker.Id && given.Receiver == listener.Id)
            return Loc.T("그때 보탠 은이 조금이나마 도움이 됐으면 했어요. 요즘은 좀 어떠세요?");

        return null;
    }

    public static string SiblingLessonGreeting(CampaignWorld world, Character speaker, Character listener, ChildhoodEpisode lesson)
    {
        if (speaker.RelationWith(listener.Id) < 0)
            return Loc.T("그날 일은 나도 기억해. 다만 그 뒤로 우리가 못다 한 이야기가 많아.");
        return lesson.Example switch
        {
            ChildhoodExample.Relief => Loc.T("그때 곡식을 나눠 주던 이야기 기억나? 한 되도 사람에 따라 하루치 끼니가 되더라."),
            ChildhoodExample.Smithing => Loc.T("달군 쇠를 모루에 올리면 소리가 어떻게 바뀌는지, 그 이야기를 했었지. 아직도 귀에 선해."),
            ChildhoodExample.WaterJourney => Loc.T("물 불어난 날 나루를 건넌 이야기를 한참 했잖아. 나루에 설 때면 그 말이 생각나."),
            ChildhoodExample.HousePeace => Loc.T("어른들이 같은 화해를 두고도 다르게 기억하던 거 생각나? 듣는 쪽에 따라 먼저 손을 내민 사람이 달랐지."),
            _ => Loc.T("장부를 보면서 이야기했지. 같은 한 줄도 누구 몫인지를 알고 나면 다르게 읽힌다고."),
        };
    }

    public static string SiblingWorkAction(ChildhoodExample example) => example switch
    {
        ChildhoodExample.Relief => Loc.T("구휼 배분표 함께 짜기"),
        ChildhoodExample.Smithing => Loc.T("함께 쇠 다루기"),
        ChildhoodExample.WaterJourney => Loc.T("나루 기록 함께 읽기"),
        ChildhoodExample.HouseholdLedger => Loc.T("함께 장부 맞추기"),
        ChildhoodExample.HousePeace => Loc.T("두 가문의 기록 함께 읽기"),
        _ => Loc.T("배운 일 함께 이어가기"),
    };

    public static string SiblingReunionResult(SiblingReunionChoice choice) => choice switch
    {
        SiblingReunionChoice.WorkTogether => Loc.T("어릴 적 맡았던 일을 다시 함께 해내 가문의 이름을 높였다."),
        SiblingReunionChoice.SeekCounsel => Loc.T("형제자매가 어릴 적처럼 서로의 말을 끝까지 들어 주었다."),
        SiblingReunionChoice.RememberOnRoad => Loc.T("길에서 뜻밖에 마주쳐 어릴 적 이야기를 나눴다."),
        _ => Loc.T("그날의 이야기를 다시 나누며 서로 마음을 조금 더 열었다."),
    };

    public static string Tone(TalkTone tone) => tone switch
    {
        TalkTone.Greeting => Loc.T("첫인사"),
        TalkTone.Friendly => Loc.T("정담"),
        TalkTone.Banter => Loc.T("잡담"),
        TalkTone.Rivalry => Loc.T("신경전"),
        TalkTone.Grudge => Loc.T("앙금"),
        TalkTone.Romance => Loc.T("연정"),
        TalkTone.Advice => Loc.T("충고"),
        TalkTone.Boast => Loc.T("자랑"),
        TalkTone.Challenge => Loc.T("도전"),
        TalkTone.Oath => Loc.T("맹세"),
        TalkTone.Taste => Loc.T("취향 이야기"),
        _ => Loc.T("뜻을 밝힘"),
    };

    public static string Kind(RumourKind kind) => kind switch
    {
        RumourKind.Victory => Loc.T("승전 소식"),
        RumourKind.Fell => Loc.T("전사 소식"),
        RumourKind.Captured => Loc.T("포로 소식"),
        RumourKind.Wed => Loc.T("혼인 소식"),
        RumourKind.Tournament => Loc.T("무예 대회 소식"),
        RumourKind.Outlaws => Loc.T("도적 소식"),
        RumourKind.Legend => Loc.T("전설 소식"),
        RumourKind.Conquest => Loc.T("함락 소식"),
        RumourKind.Duel => Loc.T("결투 소식"),
        RumourKind.ReliefDelivered => Loc.T("구호 소식"),
        RumourKind.SharedMemorial => Loc.T("위령제 소식"),
        _ => Loc.T("떠도는 이야기"),
    };

    /// <summary>The person's aim and where it takes them, in a line, or an empty string.</summary>
    public static string Aim(CampaignRun run, Character person)
    {
        CampaignWorld world = run.World;
        if (world.AimOf(person) is not { } aim || world.SoulOf(person.Id) is not { } soul)
        {
            return string.Empty;
        }

        string text = Loc.F("뜻: {0}", aim.Names.Local());
        if (soul.TargetPerson >= 0 && aim.Kind is AimKind.Vengeance or AimKind.Love)
        {
            text += Loc.F(" ({0})", run.PersonName(soul.TargetPerson));
        }

        if (soul.Target >= 0 && aim.Kind is not (AimKind.Rank or AimKind.Duty))
        {
            text += $" → {run.RegionName(soul.Target)}";
        }

        return text;
    }

    public static string Memory(CampaignRun run, Memory memory)
    {
        string other = memory.Other >= 0 ? run.PersonName(memory.Other) : string.Empty;
        string where = run.RegionName(memory.Region);
        return memory.Kind switch
        {
            MemoryKind.RumourUnclear or MemoryKind.RumourCorroborated or MemoryKind.RumourFabricated =>
                Loc.F("{0}에서 소문의 출처를 조사했다", where),
            MemoryKind.RumourCorrected or MemoryKind.RumourNamed => Loc.F("{0}에서 꾸며진 소문을 정정했다", where),
            MemoryKind.ReputationDefended => Loc.F("{0} {1}에서 내 흉을 보던 거짓말을 바로잡았다", PeopleText.Subject(other), where),
            MemoryKind.DefendedReputation => Loc.F("{0}에서 {1}에 관한 거짓말을 바로잡았다", where, other),
            MemoryKind.NamedByRumourInvestigator => Loc.F("{0} 내 이름을 공개하며 소문을 바로잡았다", PeopleText.Subject(other)),
            MemoryKind.RumourAftermathDiscussed => Loc.F("{0}에서 {1} 지난 소문 이야기를 나눴다", where, PeopleText.With(other)),
            MemoryKind.MetOnRoad => Loc.F("이동 중 {1} 인사를 나눴다, {0}", run.WayName(memory.Value, memory.Region), PeopleText.With(other)),
            MemoryKind.SetOutTogether => Loc.IsEnglish
                ? $"Set out from {where} with {other} toward {run.RegionName(memory.Value)}."
                : $"{where}에서 {PeopleText.With(other)} 함께 {run.RegionName(memory.Value)} 쪽으로 길을 나섰다.",
            MemoryKind.Met => Loc.F("{0}에서 {1} 이야기를 나눴다", where, PeopleText.With(other)),
            MemoryKind.Befriended => Loc.F("{0} 벗이 되었다", PeopleText.With(other)),
            MemoryKind.MarriedUnderHousePeace => Loc.F("{0} 혼인했다. 두 가문이 화해한 곳은 {1}이었다.", PeopleText.With(other), where),
            MemoryKind.FaithKeptByInheritedAccord =>
                Loc.F("{0} 선대가 남긴 {1}의 약속을 지켜 주어 내 믿음을 이어 갔다.", PeopleText.Subject(other), where),
            MemoryKind.FaithKeptByWrittenAccord =>
                Loc.F("어릴 적 적은 {0}의 화해 이야기를 {1}에게 보여 주고 내 믿음을 지켰다.", where, other),
            MemoryKind.RoadDirectionsStoryHeard => memory.Value > 0
                ? Loc.F("{0}에게 {1}의 우물 자리를 알려 주었다.", other, where)
                : Loc.F("{0}에게 {1}까지 다녀온 이야기를 들었다.", other, where),
            MemoryKind.BackedHeirWhoHeardBothHouses =>
                Loc.F("{0}의 상속을 지지했다. 그날 우리 집안의 이야기도 잊지 않고 들려주었다.", other),
            MemoryKind.AcceptedAfterHouseLesson => memory.Value == (int)ChildhoodResponse.HearThem
                ? Loc.F("{0}에게 두 집안의 이야기를 듣고 화해를 받아들였다.", other)
                : Loc.F("{0} 어릴 적 적어 둔 약속을 보여 줘 휴전에 동의했다.", PeopleText.Subject(other)),
            MemoryKind.Quarrelled => Loc.F("{0} 크게 다퉜다", PeopleText.With(other)),
            MemoryKind.ChildhoodHeard when memory.Value == (int)ChildhoodExample.HouseholdLedger =>
                Loc.F("{0}에서 {1} 우리 집 살림에 대한 내 걱정을 끝까지 들어 줬다.", where, PeopleText.Subject(other)),
            MemoryKind.ChildhoodTrusted when memory.Value == (int)ChildhoodExample.HouseholdLedger =>
                Loc.F("{0}에서 {1} 장부와 심부름 돈을 처음 내게 맡겼다.", where, PeopleText.Subject(other)),
            MemoryKind.ChildhoodHeard when memory.Value == (int)ChildhoodExample.WaterJourney =>
                Loc.F("{0}에서 {1} 물길에 대한 내 질문을 끝까지 들어 줬다.", where, PeopleText.Subject(other)),
            MemoryKind.ChildhoodTrusted when memory.Value == (int)ChildhoodExample.WaterJourney =>
                Loc.F("{0}에서 {1} 여행 수첩을 내게 맡겼다.", where, PeopleText.Subject(other)),
            MemoryKind.ChildhoodHeard when memory.Value == (int)ChildhoodExample.HousePeace =>
                Loc.F("{0}에서 {1} 같은 화해를 두고 왜 두 가문의 이야기가 다른지 함께 생각했다.", where, PeopleText.With(other)),
            MemoryKind.ChildhoodTrusted when memory.Value == (int)ChildhoodExample.HousePeace =>
                Loc.F("{0}에서 {1} 두 가문의 화해 이야기를 양쪽 말 그대로 적어 보라고 했다.", where, PeopleText.Subject(other)),
            MemoryKind.ChildhoodHeard => Loc.F("{0}에서 본 일을 {1} 끝까지 들어 줬다", where, PeopleText.Subject(other)),
            MemoryKind.ChildhoodTrusted => Loc.F("{0}에서 {1} 작은 몫을 맡겨 주었다", where, PeopleText.Subject(other)),
            MemoryKind.IndependentLessonGiven => Loc.F("{0} 학당에서 {1}에게 {2} 수업을 열었다", where, other, PeopleText.Ability((Ability)memory.Value)),
            MemoryKind.LearnedAtIndependentSchool => Loc.F("{0} 학당에서 {1}에게 {2} 배웠다", where, other, PeopleText.Object(PeopleText.Ability((Ability)memory.Value))),
            MemoryKind.PilgrimHelpReceived => Loc.F("{0}에서 {1}에게 순례 여비를 받았다", where, other),
            MemoryKind.PilgrimHelpGiven => Loc.F("{0}에서 {1}의 순례 여비를 보탰다", where, other),
            MemoryKind.PilgrimAccountHeard => Loc.F("{0}에서 {1}의 순례 이야기를 들었다", where, other),
            MemoryKind.PilgrimAccountShared => Loc.F("{0}에서 {1}에게 {2} 순례 이야기를 들려줬다", where, other, run.RegionName(memory.Value)),
            MemoryKind.PilgrimLetterSent => Loc.F("성지 {0}에 닿아 {1}에게 추천장을 보냈다", where, other),
            MemoryKind.PilgrimLetterReceived => Loc.F("{0}에게서 조정 추천장을 받았다", other),
            MemoryKind.PilgrimThanked => Loc.F("성지 {0}에서 {1}의 도움을 기억했다", where, other),
            MemoryKind.PilgrimThanksReceived => Loc.F("{0} 성지에 닿았다는 인사를 전해 왔다", PeopleText.Subject(other)),
            MemoryKind.ReleasedBy => Loc.F("{0}에서 {1} 나를 풀어 주었다", where, PeopleText.Subject(other)),
            MemoryKind.ReleasedCaptive => Loc.F("{0}에서 {1} 풀어 주었다", where, PeopleText.Object(other)),
            MemoryKind.CaptiveAdviceGiven => Loc.F("{0}에서 {1}에게 {2}까지 가는 길을 알려 주었다", where, other, run.RegionName(memory.Value)),
            MemoryKind.CaptiveAdviceReceived => Loc.F("{0}에서 {1} {2}까지 가는 길을 알려 주었다", where, PeopleText.Subject(other), run.RegionName(memory.Value)),
            MemoryKind.DisplacedByMarketHunger => Loc.F("{0}에 식량이 떨어져 {1}으로 피란길에 올랐다.", run.RegionName(memory.Region), run.RegionName(memory.Value)),
            MemoryKind.ReturnedAfterMarketRecovery when memory.Other >= 0 =>
                Loc.F("{0} 덕에 {1}에 무사히 돌아왔다.", other, where),
            MemoryKind.ReturnedAfterMarketRecovery => Loc.F("식량 사정이 나아진 {0}에 돌아왔다.", where),
            MemoryKind.WitnessedSponsoredRelief => Loc.F("{0}에 {1} 보낸 식량 수레가 도착해 장터 식량 재고가 {2}%에 이르렀다.", where, PeopleText.Subject(other), memory.Value),
            MemoryKind.WitnessedEscortedRelief => Loc.F("{0}의 장터를 살린 구호 수레를 {1} 성문까지 지켰다.", where, PeopleText.Subject(other)),
            MemoryKind.WitnessedMarketRelief => Loc.F("{0}에서 {1}의 구호로 장터 식량 재고가 {2}%에 이른 것을 보았다.", where, other, memory.Value),
            MemoryKind.MarketHomeDetour => Loc.F("귀향길에 산적이 있는 {0} 구간을 피해 돌아갔다.", run.WayName(memory.Value)),
            MemoryKind.ShownMarketHomeRoad => Loc.F("{1}에게 {0}(으)로 돌아가는 길을 들었다", where, other),
            MemoryKind.ReceivedRoadFood when (uint)memory.Value < (uint)run.World.CommodityList.Count =>
                Loc.F("길에서 {0}에게 {1} 한 몫을 받았다.", other, run.World.CommodityList[memory.Value].Names.Local()),
            MemoryKind.DisplacedByHardship when (uint)memory.Value < (uint)run.World.HardshipList.Count =>
                Loc.F("{0}에서 겪은 재해로 피신했다, {1}", where, run.World.HardshipList[memory.Value].Names.Local()),
            MemoryKind.ReturnedAfterRelief => Loc.F("{0} 구호 소식을 듣고 {1}에 돌아왔다", PeopleText.Subject(other), where),
            MemoryKind.StayedWithFamilyAfterRelief => Loc.F("{0}에 구호가 닿았다는 소식을 듣고 가족이 있는 {1}에 남았다",
                where, run.RegionName(memory.Value)),
            MemoryKind.WonDuel => Loc.F("결투에서 {0} 꺾었다", PeopleText.Object(other)),
            MemoryKind.LostDuel => Loc.F("결투에서 {0}에게 졌다", other),
            MemoryKind.SwornKin => Loc.F("{0}하고 의형제를 맺었다", other),
            MemoryKind.Courted => Loc.F("{0}에게 마음을 전했다", other),
            MemoryKind.Wed => Loc.F("{0} 혼인했다", PeopleText.With(other)),
            MemoryKind.TakenIn => Loc.F("{0}의 조정에 받아들여졌다", other),
            MemoryKind.TurnedAway => Loc.F("{0}에게 문전박대를 당했다", other),
            MemoryKind.BeatInBattle => Loc.F("{0}에서 {1} 무찔렀다", where, PeopleText.Object(other)),
            MemoryKind.BeatenInBattle => Loc.F("{0}에서 {1}에게 졌다", where, other),
            MemoryKind.SawWonder => Loc.F("{0}의 성지를 보았다", where),
            MemoryKind.CameHome => Loc.F("고향 {0}에 돌아왔다", where),
            MemoryKind.Studied => Loc.F("{0}에서 배움을 얻었다", where),
            MemoryKind.SawNewLand => Loc.F("{0}까지 가 보았다", where),
            MemoryKind.MadeFortune => Loc.F("{0}에서 은 {1}을 벌었다", where, memory.Value),
            MemoryKind.GaveUp => Loc.T("뜻을 접었다"),
            MemoryKind.MetHero => Loc.F("{0}에게 뜻을 털어놓았다", other),
            MemoryKind.LeftCourt => Loc.F("{0}의 조정을 떠났다", run.FactionName(memory.Value)),
            MemoryKind.SpoilsCaredForTroops => Loc.F("{0}에서 {1} 병사들을 먼저 챙겼다", where, PeopleText.Subject(other)),
            MemoryKind.SpoilsKeptAuthority => Loc.F("{0}에서 {1} 몫으로 남긴 전리품에 쓸 데가 있다고 보았다", where, other),
            MemoryKind.SpoilsSpentTooFreely => Loc.F("{0}에서 {1}의 전리품 분배가 너무 후했다고 여겼다", where, other),
            MemoryKind.SpoilsKeptTooMuch => Loc.F("{0}에서 {1}의 전리품 몫이 지나쳤다고 여겼다", where, other),
            MemoryKind.BattlePledgeKept => memory.Value == (int)BattlePledge.Homecoming
                ? Loc.F("{0}에서 병사들을 살려 데려오겠다는 약속을 지켰다", where) : Loc.F("{0}에서 승리하겠다는 군령을 지켰다", where),
            MemoryKind.BattlePledgeBroken => memory.Value == (int)BattlePledge.Homecoming
                ? Loc.F("{0}에서 병사들을 살려 데려오겠다는 약속을 어겼다", where) : Loc.F("{0}에서 장담한 승리를 거두지 못했다", where),
            MemoryKind.WitnessedBattlePledgeKept => Loc.F("{0}에서 {1} 군령을 지키는 모습을 보았다", where, PeopleText.Subject(other)),
            MemoryKind.WitnessedBattlePledgeBroken => Loc.F("{0}에서 {1} 군령을 어기는 모습을 보았다", where, PeopleText.Subject(other)),
            MemoryKind.KitchenRecipient => Loc.F("{0}에서 {1}의 가족으로서 {2} 나눈 군량을 받았다",
                where, run.PersonName(memory.Value), PeopleText.Subject(other)),
            MemoryKind.KitchenWatchKept => Loc.F("{0}에서 군량을 나눈 {1}의 부상병을 {2}에서 한 시간 돌봤다",
                where, other, run.RegionName(memory.Value)),
            MemoryKind.KitchenWatchReceived => Loc.F("{0}에서 군량을 나눈 뒤 {1}에서 {2} 우리 부상병 곁을 지켜 주었다",
                where, run.RegionName(memory.Value), PeopleText.Subject(other)),
            MemoryKind.FieldKitchenWounded => Loc.F("{0}에서 군량으로 죽을 끓여 중상병 {1}명을 돌봤다", where, memory.Value),
            MemoryKind.FieldKitchenVillage => Loc.F("{0} 주민들에게 군량 {1}인분을 나눴다", where, memory.Value),
            MemoryKind.WitnessedKitchenWounded => Loc.F("{0}에서 {1} 중상병 {2}명에게 죽을 끓여 주는 모습을 보았다", where, PeopleText.Subject(other), memory.Value),
            MemoryKind.WitnessedKitchenVillage => Loc.F("{0}에서 {1} 주민들에게 군량 {2}인분을 나눠 주는 모습을 보았다", where, PeopleText.Subject(other), memory.Value),
            MemoryKind.RescuedByCompanion => Loc.IsEnglish
                ? $"At {where}, {other} paid {memory.Value} silver to free me."
                : $"{where}에서 {PeopleText.Subject(other)} 몸값 {memory.Value}푼을 내고 나를 구했다",
            MemoryKind.RescuedLeader => Loc.IsEnglish
                ? $"At {where}, I paid {memory.Value} silver to free {other}."
                : $"{where}에서 몸값 {memory.Value}푼을 내고 {PeopleText.Object(other)} 구했다",
            MemoryKind.FoughtBeside => memory.Value == 1 ? Loc.F("{0}에서 {1} 나란히 싸워 이겼다", where, PeopleText.With(other)) : Loc.F("{0}에서 {1} 함께 싸웠으나 졌다", where, PeopleText.With(other)),
            MemoryKind.RodeWith => Loc.F("{0} 함께 전장으로 나섰다", PeopleText.With(other)),
            MemoryKind.Mourned => Loc.F("{0} 잃고 슬퍼했다", PeopleText.Object(other)),
            MemoryKind.MournedBattleDead => Loc.F("전투에서 {0} 잃었다", PeopleText.Object(other)),
            MemoryKind.HonoredMyFallen => Loc.F("{0}의 위령제에서 {1} {2} 기렸다", where,
                PeopleText.Subject(other), PeopleText.Object(run.PersonName(memory.Value))),
            MemoryKind.HeardMyFallenHonored => Loc.F("{0}의 위령제에서 {1} {2} 기렸다는 소식을 들었다", where,
                PeopleText.Subject(other), PeopleText.Object(run.PersonName(memory.Value))),
            MemoryKind.MemorialVisitInvitation => Loc.F("{0}에게서 {1}으로 와 달라는 전갈을 받았다", other, where),
            MemoryKind.MemorialStoryHeard => Loc.F("{0}에서 {1}에게 {2} 이야기를 들었다", where, other, run.PersonName(memory.Value)),
            MemoryKind.MemorialStoryShared => Loc.F("{0}에서 {1}에게 {2} 이야기를 들려주었다", where, other, run.PersonName(memory.Value)),
            MemoryKind.PassedOverMyFallen => Loc.F("{0}의 위령제에서 {1}의 이름이 빠졌다", where, run.PersonName(memory.Value)),
            MemoryKind.OutlivedFoe => Loc.F("숙적 {0} 먼저 세상을 떴다", PeopleText.Subject(other)),
            MemoryKind.PersonalSupportReceived => memory.Value > 0
                ? Loc.F("{0}에서 {1}에게 은 {2}냥을 받았다", where, other, memory.Value)
                : Loc.F("{0}에서 {1} 내 이야기를 들어 주었다", where, PeopleText.Subject(other)),
            MemoryKind.PersonalSupportGiven => memory.Value > 0
                ? Loc.F("{0}에서 {1}에게 은 {2}냥을 건넸다", where, other, memory.Value)
                : Loc.F("{0}에서 {1}의 이야기를 들어 주었다", where, other),
            MemoryKind.PersonalSupportTurnedDown => Loc.F("{0}에서 {1} 내 부탁을 받아들이지 않았다", where, PeopleText.Subject(other)),
            MemoryKind.PersonalSupportDeclined => Loc.F("{0}에서 {1}의 부탁을 받아들이지 않았다", where, other),
            MemoryKind.ReturnedPersonalSupport => Loc.F("{0}에서 {1}에게 길양식을 건네 예전 도움에 보답했다", where, other),
            MemoryKind.PersonalFavorRepaid => memory.Value > 0
                ? Loc.F("{0}에서 {1}에게 은 {2}냥으로 은혜를 갚았다", where, other, memory.Value)
                : Loc.F("{0}에서 시간을 내어 {1}의 은혜에 보답했다", where, other),
            MemoryKind.PersonalFavorReturned => memory.Value > 0
                ? Loc.F("{0}에서 {1} 내 은혜를 은 {2}냥으로 갚았다", where, PeopleText.Subject(other), memory.Value)
                : Loc.F("{0}에서 {1} 나를 위해 시간을 내 주었다", where, PeopleText.Subject(other)),
            MemoryKind.PersonalFavorProvisionsReceived => Loc.F("{0}에서 {1} 내 은혜에 보답해 길양식을 내주었다", where, PeopleText.Subject(other)),
            MemoryKind.TownReferral => Loc.F("{0}에서 {1} 고을 사이에 오간 도움을 보고했다", where, PeopleText.Subject(run.PersonName(memory.Value))),
            MemoryKind.CourtReferral => Loc.F("{0}에서 {1} 상대 조정과 쌓은 신뢰를 보고했다", where, PeopleText.Subject(run.PersonName(memory.Value))),
            MemoryKind.SharedMarketShift => Loc.F("{0}에서 {1} 함께 짐을 날라 은 {2}냥을 벌었다", where, PeopleText.With(other), memory.Value),
            _ => string.Empty,
        };
    }

    /// <summary>The ends of the facets the person is plainly marked by, strongest first ("대담, 냉혹"), or an empty string.</summary>
    public static string Nature(CampaignWorld world, Character person)
    {
        if (world.SoulOf(person.Id) is not { Tempered: true } soul)
        {
            return string.Empty;
        }

        var marked = new List<(int Strength, string Word)>();
        foreach (Facet facet in Enum.GetValues<Facet>())
        {
            int value = soul.FacetOf(facet);
            if (Math.Abs(value) >= CampaignWorld.MarkedFacet && world.FacetName(facet) is { } names)
            {
                marked.Add((Math.Abs(value), (value > 0 ? names.High : names.Low).Local()));
            }
        }

        return string.Join(", ", marked.OrderByDescending(m => m.Strength).Take(4).Select(m => m.Word));
    }

    /// <summary>The realm's character (기풍): its marked facets in words, strongest first.</summary>
    public static string Ethos(CampaignWorld world, int faction)
    {
        var marked = new List<(int Strength, string Word)>();
        foreach (Facet facet in Enum.GetValues<Facet>())
        {
            int value = world.EthosOf(faction, facet);
            if (Math.Abs(value) >= CampaignWorld.MarkedFacet && world.FacetName(facet) is { } names)
            {
                marked.Add((Math.Abs(value), (value > 0 ? names.High : names.Low).Local()));
            }
        }

        return string.Join(", ", marked.OrderByDescending(m => m.Strength).Take(4).Select(m => m.Word));
    }

    /// <summary>What an estate wants in a ruler, in words: the ends of the facets it weighs.</summary>
    public static string Likes(CampaignWorld world, IReadOnlyList<FacetValue> likes) =>
        string.Join(", ", likes.OrderByDescending(l => Math.Abs(l.Value)).Select(l => world.FacetName(l.Facet) is { } names ? (l.Value > 0 ? names.High : names.Low).Local() : l.Facet.ToString()));

    /// <summary>Every facet with its value, in two short lines.</summary>
    public static List<string> Facets(CampaignWorld world, Character person)
    {
        var lines = new List<string>();
        if (world.SoulOf(person.Id) is not { Tempered: true } soul)
        {
            return lines;
        }

        var parts = new List<string>();
        foreach (Facet facet in Enum.GetValues<Facet>())
        {
            string name = world.FacetName(facet)?.Names.Local() ?? facet.ToString();
            parts.Add(Loc.F("{0} {1}", name, Meter(soul.FacetOf(facet))));
        }

        lines.Add(string.Join("   ", parts.Take(4)));
        lines.Add(string.Join("   ", parts.Skip(4)));
        return lines;
    }

    /// <summary>How the person weighs choices (the AI's reading of them), the marked values only: "대담 +62, 복수심 +41".</summary>
    public static string Judgement(CampaignWorld world, Character person)
    {
        AiPersonality p = world.PersonalityOf(person);
        var parts = new List<(int Strength, string Text)>();
        void Add(string name, int value)
        {
            if (Math.Abs(value) >= 25)
            {
                parts.Add((Math.Abs(value), Loc.F("{0} {1}", name, value > 0 ? $"+{value}" : $"{value}")));
            }
        }

        Add(Loc.T("대담"), p.Boldness);
        Add(Loc.T("자비"), p.Compassion);
        Add(Loc.T("탐욕"), p.Greed);
        Add(Loc.T("명예"), p.Honor);
        Add(Loc.T("합리"), p.Rationality);
        Add(Loc.T("사교"), p.Sociability);
        Add(Loc.T("복수심"), p.Vengefulness);
        Add(Loc.T("열의"), p.Zeal);
        Add(Loc.T("활력"), p.Energy);
        return string.Join(", ", parts.OrderByDescending(x => x.Strength).Take(5).Select(x => x.Text));
    }

    /// <summary>A facet as a little five-step gauge and its value: "■■■□□ +24".</summary>
    private static string Meter(int value)
    {
        int filled = Math.Clamp((value + 100 + 20) / 40, 0, 5);
        return new string('■', filled) + new string('□', 5 - filled) + (value >= 0 ? $" +{value}" : $" {value}");
    }

    /// <summary>The person's quirks by name, or an empty string.</summary>
    public static string Quirks(CampaignWorld world, Character person)
    {
        if (world.SoulOf(person.Id) is not { } soul || soul.Quirks.Count == 0)
        {
            return string.Empty;
        }

        return string.Join(", ", soul.Quirks.Where(q => q < world.QuirkList.Count).Select(q => world.QuirkList[q].Names.Local()));
    }

    /// <summary>The descriptions of the person's quirks, one per line.</summary>
    public static IEnumerable<string> QuirkLines(CampaignWorld world, Character person)
    {
        if (world.SoulOf(person.Id) is not { } soul)
        {
            yield break;
        }

        foreach (int q in soul.Quirks)
        {
            if (q < world.QuirkList.Count && world.QuirkList[q] is { } quirk)
            {
                yield return quirk.Description is { } d ? Loc.F("{0}: {1}", quirk.Names.Local(), d.Local()) : quirk.Names.Local();
            }
        }
    }

    /// <summary>How the person talks, by name, or an empty string.</summary>
    public static string Voice(CampaignWorld world, Character person) =>
        world.SoulOf(person.Id) is { Voice: >= 0 } soul && soul.Voice < world.VoiceList.Count ? world.VoiceList[soul.Voice].Names.Local() : string.Empty;

    /// <summary>Where two people's tastes meet or clash: pairs of their quirks, as "술고래, 노래꾼" lines.</summary>
    public static (List<string> Meet, List<string> Clash) Tastes(CampaignWorld world, Character a, Character b)
    {
        var meet = new List<string>();
        var clash = new List<string>();
        if (world.SoulOf(a.Id) is not { } sa || world.SoulOf(b.Id) is not { } sb)
        {
            return (meet, clash);
        }

        foreach (int qa in sa.Quirks)
        {
            foreach (int qb in sb.Quirks)
            {
                if (qa >= world.QuirkList.Count || qb >= world.QuirkList.Count)
                {
                    continue;
                }

                QuirkDef x = world.QuirkList[qa];
                QuirkDef y = world.QuirkList[qb];
                string pair = qa == qb ? x.Names.Local() : Loc.F("{0}, {1}", x.Names.Local(), y.Names.Local());
                if (qa == qb || x.Likes.Intersect(y.Likes).Any())
                {
                    meet.Add(pair);
                }
                else if (x.Likes.Intersect(y.Dislikes).Any() || x.Dislikes.Intersect(y.Likes).Any())
                {
                    clash.Add(pair);
                }
            }
        }

        return (meet, clash);
    }

    /// <summary>A remark as "name: “words”".</summary>
    public static string Remark(CampaignRun run, Remark remark)
    {
        CampaignWorld world = run.World;
        if (remark.Reaction < 0 || remark.Reaction >= world.ReactionList.Count)
        {
            return string.Empty;
        }

        string a = run.PersonName(remark.Person);
        string b = remark.Other >= 0 ? run.PersonName(remark.Other) : Loc.T("누군가");
        string words = Fill(world.ReactionList[remark.Reaction].Text.Local(), a, b, run.RegionName(remark.Region), string.Empty);
        return $"{a}: {words}";
    }

    /// <summary>What the person was seen doing with a free stretch of the day, as a line, or an empty string.</summary>
    public static string Habit(CampaignWorld world, Character person) =>
        world.HabitOf(person) is { } habit ? Loc.F("요즘: {1}", person.Shown(), habit.Text.Local()) : string.Empty;

    /// <summary>Why an officer stopped riding with an army.</summary>
    public static string Parting(OfficerParting why) => why switch
    {
        OfficerParting.ArmyGone => Loc.T("군이 흩어짐"),
        OfficerParting.Lost => Loc.T("쓰러지거나 사로잡힘"),
        OfficerParting.Called => Loc.T("다른 소임"),
        OfficerParting.Peace => Loc.T("싸움이 끝남"),
        _ => Loc.T("돌려보냄"),
    };

    public static string Bond(BondKind bond) => bond switch
    {
        BondKind.Spouse => Loc.T("배우자"),
        BondKind.Sworn => Loc.T("의형제"),
        BondKind.Kin => Loc.T("혈육"),
        BondKind.Lover => Loc.T("연인"),
        BondKind.Mentor => Loc.T("스승"),
        BondKind.Comrade => Loc.T("전우"),
        BondKind.Friend => Loc.T("벗"),
        BondKind.Nemesis => Loc.T("숙적"),
        BondKind.Rival => Loc.T("앙숙"),
        _ => Loc.T("아는 사이"),
    };

    public static string Reason(OpinionReason reason) => reason switch
    {
        OpinionReason.History => Loc.T("함께 겪은 일"),
        OpinionReason.Nature => Loc.T("성향 궁합"),
        OpinionReason.Culture => Loc.T("같은 겨레"),
        OpinionReason.Spouse => Loc.T("부부"),
        OpinionReason.Kin => Loc.T("혈육"),
        OpinionReason.Sworn => Loc.T("의형제"),
        OpinionReason.Nemesis => Loc.T("숙적"),
        OpinionReason.Friendship => Loc.T("우정"),
        OpinionReason.Quarrel => Loc.T("다툼"),
        OpinionReason.Shamed => Loc.T("결투의 치욕"),
        OpinionReason.Beaten => Loc.T("싸움에서 짐"),
        OpinionReason.TakenIn => Loc.T("받아 준 은혜"),
        OpinionReason.TurnedAway => Loc.T("문전박대"),
        OpinionReason.Taught => Loc.T("가르침"),
        OpinionReason.Comrades => Loc.T("함께 싸운 정"),
        OpinionReason.Spoils => Loc.T("전리품을 나눈 일"),
        OpinionReason.MemorialRite => Loc.T("싸움터에서 지낸 위령제"),
        _ => Loc.T("주군"),
    };
}
