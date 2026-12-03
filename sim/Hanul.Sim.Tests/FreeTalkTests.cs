using Hanul.Shared.Sense;
using Hanul.Shared.Talk;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

/// <summary>Free talk: typed words find their topic and the person answers as themselves.</summary>
public sealed class FreeTalkTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly Lazy<FreeTalk> Talk = new(() => FreeTalk.For(FreeTalk.LoadTopics(RepoPaths.ContentRoot), SenseModels.Table.Value));
    private static readonly Lazy<FreeTalk> Deep = new(() => FreeTalk.For(FreeTalk.LoadTopics(RepoPaths.ContentRoot), SenseModels.Transformer.Value));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private readonly ITestOutputHelper _out;

    public FreeTalkTests(ITestOutputHelper output)
    {
        _out = output;
    }

    [Theory]
    [InlineData("요즘 잘 지내?", "how_are_you")]
    [InlineData("너 이름이 뭐야", "name")]
    [InlineData("결혼은 했어?", "spouse")]
    [InlineData("애들은 잘 커요?", "children")]
    [InlineData("넌 꿈이 뭐냐", "aim")]
    [InlineData("어떤 신을 믿어?", "faith")]
    [InlineData("술이나 한잔 하자", "drink")]
    [InlineData("최근에 무슨 소문 들었어?", "rumours")]
    [InlineData("힘내요, 많이 슬프겠어요", "comfort")]
    [InlineData("잘 가요 또 봐요", "farewell")]
    [InlineData("what's your name?", "name")]
    [InlineData("are you married", "spouse")]
    [InlineData("what do you dream of", "aim")]
    [InlineData("buy you a drink?", "drink")]
    [InlineData("tell me about the war", "war")]
    [InlineData("see you around", "farewell")]
    [InlineData("I'm so sorry", "sorry")]
    [InlineData("you are an idiot", "curse")]
    public void PlainWordsFindTheirTopic(string said, string topic)
    {
        TopicMatch match = Talk.Value.Understand(said);
        _out.WriteLine($"{said} -> {match.Topic?.Name} {match.Score:0.00}");
        Assert.Equal(topic, match.Topic?.Name);
    }

    /// <summary>Phrasings written apart from the topics' examples, to keep the matcher honest.</summary>
    private static readonly (string Said, string Topic)[] HeldOut =
    {
        ("요새 어떻게 사세요", "how_are_you"),
        ("성함 좀 여쭤도 될까요", "name"),
        ("짝은 찾으셨소", "spouse"),
        ("슬하에 자식은 있소", "children"),
        ("살면서 이루고 싶은 게 뭐요", "aim"),
        ("매일 기도 드리시나요", "faith"),
        ("주막 가서 한잔 걸칠까", "drink"),
        ("이 근처에 무슨 일이 있었소", "rumours"),
        ("마음 고생 많으셨겠어요", "comfort"),
        ("조심히 가세요", "farewell"),
        ("이 마을 사람들은 어때요", "place"),
        ("솜씨가 기가 막히네요", "praise"),
        ("너 같은 겁쟁이는 처음 본다", "curse"),
        ("칼 한번 맞대 볼까", "bout"),
        ("당신을 마음에 두고 있었소", "romance"),
        ("무슨 일로 먹고 사시오", "work"),
        ("적군이 쳐들어올까요", "war"),
        ("올해 몇이시오", "age"),
        ("오늘 바람이 차네", "weather"),
        ("저녁은 드셨소", "food"),
        ("나를 믿을 수 있겠소", "hero"),
        ("노래 한 자락 들려 드릴까요", "music"),
        ("돈 좀 융통해 줄 수 있소", "loan"),
        ("가르침을 청합니다", "teach"),
        ("그 일은 정말 미안했소", "sorry"),
        ("how's the family", "family"),
        ("what god do you pray to", "faith"),
        ("who's in charge around here", "lord"),
        ("fancy an ale", "drink"),
        ("you look tired, are you all right", "how_are_you"),
        ("I'm terribly sorry for what happened to your brother", "comfort"),
        ("spar with me", "bout"),
        ("what scares you the most", "fear"),
        ("what do you think about me", "hero"),
        ("do you remember the old days", "past"),
        ("what do you do for a living", "work"),
        ("it's freezing out here", "weather"),
        ("any word on the street", "rumours"),
        ("I owe you one", "thanks"),
        ("safe travels", "farewell"),
    };

    /// <summary>Phrasings written after the tuning was done and never fed back into the examples, keys or weights.</summary>
    private static readonly (string Said, string Topic)[] Unseen =
    {
        ("어르신 오늘 몸은 좀 어떠세요", "how_are_you"),
        ("자네 이름이 뭔가", "name"),
        ("집사람은 요즘 어때요", "spouse"),
        ("아들놈은 장가갔소?", "children"),
        ("당신의 꿈은 무엇이오", "aim"),
        ("무슨 장사를 하시오", "work"),
        ("틈나면 뭘 즐기시오", "way"),
        ("천지신명을 믿으시오", "faith"),
        ("이 땅의 주인은 누구요", "lord"),
        ("전쟁이 끝나긴 할까", "war"),
        ("요새 들리는 풍문이 있소?", "rumours"),
        ("조언 한마디 해 주시겠소", "advice"),
        ("한잔 걸치러 가세", "drink"),
        ("그대 칼솜씨가 일품이오", "praise"),
        ("이 머저리야", "curse"),
        ("다리몽둥이를 부러뜨려 주랴", "threaten"),
        ("그 마음 다 이해하오", "comfort"),
        ("당신에게 반했소", "romance"),
        ("웃긴 얘기 하나 해 볼까", "joke"),
        ("눈이 펑펑 오는구려", "weather"),
        ("국밥 한 그릇 하러 갑시다", "food"),
        ("이 고을은 처음인데 어떻소", "place"),
        ("예전에 같이 싸운 일 기억하오?", "past"),
        ("덕분에 살았소, 정말 고맙소", "thanks"),
        ("내가 잘못했으니 화 푸시오", "sorry"),
        ("그럼 이만 가 보겠소, 몸 성히 계시오", "farewell"),
        ("창 쓰는 법 좀 알려 주시오", "teach"),
        ("은자 스무 냥만 빌려주시오", "loan"),
        ("나와 한판 겨루겠소?", "bout"),
        ("노래 한 곡 들려 드리리다", "music"),
        ("연세가 꽤 드셨구려", "age"),
        ("제일 두려운 게 뭐요", "fear"),
        ("how is your spouse these days", "spouse"),
        ("do you have a family", "family"),
        ("what is your heart's desire", "aim"),
        ("what do you worship", "faith"),
        ("war is coming, isn't it", "war"),
        ("have a drink with me", "drink"),
        ("thank you kindly", "thanks"),
        ("I'm off, take care of yourself", "farewell"),
    };

    [Fact]
    public void MostWordsNeverSeenBeforeStillFindTheirTopic() => HeldOutScore(Talk.Value, HeldOut, 8);

    [Fact]
    public void TheTransformerUnderstandsHeldOutWordsBetter() => HeldOutScore(Deep.Value, HeldOut, 9);

    [Fact]
    public void UntunedPhrasingsAreMostlyUnderstoodAndBetterByTheTransformer()
    {
        int table = HeldOutScore(Talk.Value, Unseen, 7);
        int deep = HeldOutScore(Deep.Value, Unseen, 8);
        Assert.True(deep >= table, $"the transformer understood {deep}, the table {table}");
    }

    private int HeldOutScore(FreeTalk talk, (string Said, string Topic)[] set, int tenths)
    {
        int right = 0;
        foreach ((string said, string topic) in set)
        {
            TopicMatch match = talk.Understand(said);
            if (match.Topic?.Name == topic)
            {
                right++;
            }
            else
            {
                _out.WriteLine($"miss: {said} -> {match.Topic?.Name ?? "(none)"} {match.Score:0.00}, wanted {topic}");
            }
        }

        _out.WriteLine($"{right}/{set.Length}");
        Assert.True(right * 10 >= set.Length * tenths, $"only {right} of {set.Length} held-out phrasings understood");
        return right;
    }

    [Fact]
    public void GibberishIsNotUnderstood()
    {
        foreach (FreeTalk talk in new[] { Talk.Value, Deep.Value })
        {
            foreach (string nonsense in new[] { "ㅁㄴㅇㄹ qwzx", "asdf", "purple tables dance quietly" })
            {
                TopicMatch match = talk.Understand(nonsense);
                _out.WriteLine($"{nonsense} -> {match.Topic?.Name} {match.Score:0.00}");
                Assert.Null(match.Topic);
            }
        }
    }

    [Theory]
    [InlineData("food", MemoryKind.DisplacedByMarketHunger)]
    [InlineData("place", MemoryKind.ReturnedAfterMarketRecovery)]
    public void MarketRefugeesAnswerFromTheirOwnRecentMemories(string topic, MemoryKind kind)
    {
        CampaignWorld world = Border(81);
        Character hero = world.RulerOf(0)!;
        Character[] people = world.People.Where(p => p.Id != hero.Id && p.IsAlive && world.SoulOf(p.Id) is not null).Take(2).ToArray();
        Character speaker = people[0];
        Character bystander = people[1];
        Soul soul = world.SoulOf(speaker.Id)!;
        ReplyDef reply = Assert.Single(world.Content.Replies,
            r => r.On.Contains(topic) && r.Recalls.Any(cue => cue.Kind == kind));
        Assert.False(Replies.Fits(world, reply, topic, true, speaker, hero, strict: true));

        soul.Remember(new Memory(world.Day - 121, kind, -1, 1, 0));
        Assert.False(Replies.Fits(world, reply, topic, true, speaker, hero, strict: true));

        var recent = new Memory(world.Day, kind, -1, 2, 0);
        soul.Remember(recent);
        Assert.True(Replies.Fits(world, reply, topic, true, speaker, hero, strict: true));
        Assert.False(Replies.Fits(world, reply, topic, true, bystander, hero, strict: true));
        bool heard = Enumerable.Range(0, 24).Any(turn => FreeTalk.Answer(world, topic, speaker, hero, turn)?.Memory == recent);
        Assert.True(heard);
        Assert.All(reply.Lines, line =>
        {
            Assert.Contains("{where}", line.Ko);
            Assert.Contains("{where}", line.En);
        });
    }

    [Fact]
    public void ATravellerThanksThePersonWhoActuallySharedFood()
    {
        CampaignWorld world = Border(81);
        Character donor = world.RulerOf(0)!;
        Character[] people = world.People.Where(p => p.IsAlive && p.Id != donor.Id && world.SoulOf(p.Id) is not null).Take(2).ToArray();
        Character traveller = people[0];
        Character stranger = people[1];
        var memory = new Memory(world.Day, MemoryKind.ReceivedRoadFood, donor.Id, 2, 0);
        world.SoulOf(traveller.Id)!.Remember(memory with { Day = world.Day - 49 });
        ReplyDef reply = Assert.Single(world.Content.Replies, r => r.On.Contains("food") &&
            r.Recalls.Any(cue => cue.Kind == MemoryKind.ReceivedRoadFood));
        Assert.False(Replies.Fits(world, reply, "food", true, traveller, donor, strict: true));
        world.SoulOf(traveller.Id)!.Remember(memory);
        Assert.True(Replies.Fits(world, reply, "food", true, traveller, donor, strict: true));
        Assert.False(Replies.Fits(world, reply, "food", true, traveller, stranger, strict: true));
        Assert.Contains(Enumerable.Range(0, 24), turn => FreeTalk.Answer(world, "food", traveller, donor, turn)?.Memory == memory);
    }

    [Fact]
    public void TopicIndexKeepsTheOrderOfEveryNamedReply()
    {
        CampaignWorld world = Border(81);
        ReplyDef[] all = world.Content.Replies.ToArray();
        foreach (string subject in all.SelectMany(reply => reply.On).Distinct())
        {
            Assert.Equal(all.Where(reply => reply.On.Contains(subject)), world.Content.RepliesOn(subject));
        }
        Assert.Empty(world.Content.RepliesOn("unknown-topic"));
    }

    [Fact]
    public void AnNpcSuggestsSharedWorkOnlyToTheCoworkerWhileTheMemoryIsFresh()
    {
        CampaignWorld world = Border(81);
        Character hero = world.RulerOf(0)!;
        Character[] others = world.People.Where(person => person.IsAlive && person.Id != hero.Id).Take(2).ToArray();
        Character speaker = others[0];
        Character stranger = others[1];
        Soul soul = world.SoulOf(speaker.Id)!;
        var shift = new Memory(world.Day, MemoryKind.SharedMarketShift, hero.Id, 2, 7);

        soul.Remember(shift with { Day = world.Day - 22 });
        Assert.False(FreeTalk.Answer(world, "work", speaker, hero)?.Reply.PreferRecentMemory ?? false);
        soul.Remember(shift);

        Assert.Equal("work", Talk.Value.Suggest(world, speaker, hero, 1).Single().Name);
        for (int turn = 0; turn < 20; turn++)
        {
            ReplyPick reply = FreeTalk.Answer(world, "work", speaker, hero, turn)!.Value;
            Assert.Equal(shift, reply.Memory);
            Assert.Contains("{shift_pay}", reply.Line.Ko);
            Assert.Contains("{shift_pay}", reply.Line.En);
            Assert.False(FreeTalk.Answer(world, "work", speaker, stranger, turn)?.Reply.PreferRecentMemory ?? false);
        }
    }

    [Fact]
    public void TheNewestSharedExperienceLeadsTheConversationEvenIfAnOlderOneHasMoreWeight()
    {
        CampaignWorld world = Border(81);
        Character hero = world.RulerOf(0)!;
        Character speaker = world.People.First(person => person.IsAlive && person.Id != hero.Id);
        Soul soul = world.SoulOf(speaker.Id)!;
        soul.Remember(new Memory(world.Day - 2, MemoryKind.ShownMarketHomeRoad, hero.Id, 1, 2));
        var lesson = new Memory(world.Day, MemoryKind.LearnedAtIndependentSchool, hero.Id, 2, 0);
        soul.Remember(lesson);
        for (int turn = 0; turn < 20; turn++)
        {
            Assert.Equal(lesson, FreeTalk.Answer(world, "past", speaker, hero, turn)?.Memory);
        }
    }

    [Fact]
    public void EveryTopicIsAnsweredAndTheAnswerFollowsThePerson()
    {
        CampaignWorld world = Border(81);
        Character hero = world.RulerOf(0)!;
        Character speaker = world.People.First(p => p.Id != hero.Id && p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear) && world.SoulOf(p.Id) is not null && p.Spouse < 0);
        foreach (TopicDef topic in Talk.Value.Topics)
        {
            Assert.True(world.Content.Replies.Any(r => r.On.Contains(topic.Name)), topic.Name);
        }

        Assert.NotNull(FreeTalk.Answer(world, "greet", speaker, hero));
        Assert.Null(FreeTalk.Answer(world, "no_such_topic", speaker, hero));
        ReplyDef married = world.Content.Replies.First(r => r.On.Contains("spouse") && r.When.Contains(ReplyWhen.Married) && r.Facets.Count == 0);
        Assert.False(Replies.Fits(world, married, "spouse", true, speaker, hero, strict: true));

        world.SoulOf(speaker.Id)!.Remember(new Memory(world.Day, MemoryKind.Mourned, hero.Id == 0 ? 1 : 0, 0, (int)BondKind.Kin));
        Assert.Contains(Talk.Value.Suggest(world, speaker, hero), t => t.Name is "comfort" or "how_are_you" or "family");
    }

    [Theory]
    [InlineData(MemoryKind.ReleasedBy, "t_past_8")]
    [InlineData(MemoryKind.CaptiveAdviceGiven, "t_past_9")]
    public void AFormerCaptiveRemembersTheRoadOnlyWithTheRulerWhoFreedThem(MemoryKind kind, string reply)
    {
        CampaignWorld world = Border(81);
        Character liberator = world.RulerOf(0)!;
        Character stranger = world.RulerOf(1)!;
        Character speaker = world.People.First(p => p.Id != liberator.Id && p.Id != stranger.Id
            && p.IsAlive && p.IsAdultAt(world.Day, world.DaysPerYear) && world.SoulOf(p.Id) is not null);
        ReplyDef answer = world.Content.Replies.Single(r => r.Id.Name == reply);
        Assert.False(Replies.Fits(world, answer, "past", true, speaker, liberator, strict: true));
        var memory = new Memory(world.Day, kind, liberator.Id, 3, 8);
        world.SoulOf(speaker.Id)!.Remember(memory);
        Assert.True(Replies.Fits(world, answer, "past", true, speaker, liberator, strict: true));
        Assert.False(Replies.Fits(world, answer, "past", true, speaker, stranger, strict: true));
        Assert.Contains(Talk.Value.Suggest(world, speaker, liberator), t => t.Name == "past");

        ReplyPick[] picked = Enumerable.Range(0, 24).Select(salt => FreeTalk.Answer(world, "past", speaker, liberator, salt)!.Value).ToArray();
        Assert.Contains(picked, pick => pick.Reply.Id == answer.Id && pick.Memory == memory);
        Assert.All(Enumerable.Range(0, 24), salt => Assert.NotEqual(answer.Id, FreeTalk.Answer(world, "past", speaker, stranger, salt)!.Value.Reply.Id));
    }

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
}
