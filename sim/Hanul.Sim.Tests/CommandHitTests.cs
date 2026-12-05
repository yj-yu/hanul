using Hanul.Shared.Actions;
using Hanul.Shared.Sense;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CommandHitTests
{
    private static readonly Lazy<ActionCatalog> Catalog = new(() =>
    {
        var content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        var setup = CampaignSetup.BorderWar(content, 3, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        return ActionCatalog.Build(CampaignWorld.Create(setup), ActionContent.LoadDirectory(RepoPaths.ContentRoot));
    });

    [Fact]
    public void FaithScreenAndItsActionAliasesOccupyOnlyOneRow()
    {
        CommandHit faith = Entry(MeaningKind.Menu, "map.faith", 0.8f);
        CommandHit pilgrimage = Action("pilgrimage", 0.95f);
        CommandHit holyWar = Action("holy_war", 0.9f);
        CommandHit place = Entry(MeaningKind.Place, "12", 0.7f);

        Assert.True(faith.SameDestination(pilgrimage));
        Assert.True(pilgrimage.SameDestination(holyWar));
        Assert.False(faith.SameDestination(place));
        Assert.Equal(new[] { pilgrimage, place }, CommandHit.RankDistinct(new[] { faith, pilgrimage, holyWar, place }, 2, 4));
    }

    [Fact]
    public void DuplicateActionsDoNotSpendTheActionBudget()
    {
        CommandHit faith = Action("faith", 0.95f);
        CommandHit pilgrimage = Action("pilgrimage", 0.9f);
        CommandHit dine = Action("dine", 0.8f);
        CommandHit lodge = Action("lodge", 0.7f);
        CommandHit menu = Entry(MeaningKind.Menu, "map.court", 0.6f);

        Assert.Equal(new[] { faith, dine, menu }, CommandHit.RankDistinct(new[] { faith, pilgrimage, dine, lodge, menu }, 9, 2));
    }

    [Fact]
    public void EqualScoresKeepTheFirstLabelAndDifferentDestinationsStayDistinct()
    {
        CommandHit menu = Entry(MeaningKind.Menu, "map.faith", 0.8f);
        CommandHit alias = Action("faith", 0.8f);
        CommandHit person = Entry(MeaningKind.Person, "12", 0.7f);
        CommandHit place = Entry(MeaningKind.Place, "12", 0.7f);
        CommandHit otherPlace = Entry(MeaningKind.Place, "13", 0.7f);

        Assert.Equal(new[] { menu, person, place, otherPlace }, CommandHit.RankDistinct(new[] { menu, alias, person, place, otherPlace }, 9, 4));
        Assert.Empty(CommandHit.RankDistinct(new[] { menu }, 0, 4));
    }

    [Fact]
    public void SeparateDirectActionsAndTheirTargetsAreNotMerged()
    {
        CommandHit chatA = Action("chat", 0.9f, person: 1, prefix: "interaction");
        CommandHit chatB = Action("chat", 0.8f, person: 2, prefix: "interaction");
        CommandHit sameChat = Action("chat", 0.7f, person: 1, prefix: "interaction");
        CommandHit dine = Action("dine", 0.6f);

        Assert.True(chatA.SameDestination(sameChat));
        Assert.False(chatA.SameDestination(chatB));
        Assert.Equal(new[] { chatA, chatB, dine }, CommandHit.RankDistinct(new[] { chatA, chatB, sameChat, dine }, 9, 4));
    }

    private static CommandHit Entry(MeaningKind kind, string handle, float score) =>
        new(kind, handle, string.Empty, score, new MeaningEntry(kind, handle, handle, Array.Empty<string>(), Array.Empty<string>()), null);

    private static CommandHit Action(string name, float score, int person = -1, string prefix = "action")
    {
        ActionEntry entry = Catalog.Value.Find($"core:{prefix}/{name}")!;
        Assert.NotNull(entry);
        return new CommandHit(null, name, string.Empty, score, null, new ActionOption { Entry = entry, Person = person });
    }
}
