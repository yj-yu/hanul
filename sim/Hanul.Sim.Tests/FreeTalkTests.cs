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
    private static readonly Lazy<FreeTalk> Talk = new(() => new FreeTalk(FreeTalk.LoadTopics(RepoPaths.ContentRoot),
        SenseModel.Load(File.ReadAllBytes(Path.Combine(RepoPaths.RepoRoot, "client", "assets", "sense", "sense.bin")))));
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

    [Fact]
    public void MostWordsNeverSeenBeforeStillFindTheirTopic()
    {
        int right = 0;
        foreach ((string said, string topic) in HeldOut)
        {
            TopicMatch match = Talk.Value.Understand(said);
            if (match.Topic?.Name == topic)
            {
                right++;
            }
            else
            {
                _out.WriteLine($"miss: {said} -> {match.Topic?.Name ?? "(none)"} {match.Score:0.00}, wanted {topic}");
            }
        }

        _out.WriteLine($"{right}/{HeldOut.Length}");
        Assert.True(right * 10 >= HeldOut.Length * 8, $"only {right} of {HeldOut.Length} held-out phrasings understood");
    }

    [Fact]
    public void GibberishIsNotUnderstood()
    {
        TopicMatch match = Talk.Value.Understand("ㅁㄴㅇㄹ qwzx");
        _out.WriteLine($"{match.Topic?.Name} {match.Score:0.00}");
        Assert.Null(match.Topic);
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

    private static CampaignWorld Border(ulong seed) => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon));
}
