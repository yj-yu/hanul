using Hanul.Shared.Actions;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class ActionFriendAdviceTests
{
    [Fact]
    public void LosingTheLastLivingFriendRestoresTheNeedForCompanionship()
    {
        ContentDatabase content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, 5,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon")).WithHero(new HeroSetup
        {
            GivenName = "서리",
            FamilyName = "달내",
            Culture = ContentId.Parse("core:culture/cheonwon"),
            Sex = Sex.Female,
            Age = 19,
            Abilities = new[] { 70, 45, 55, 30, 50 },
            TraitA = CharacterTrait.Brave,
            TraitB = CharacterTrait.Wanderer,
        }));
        Character hero = world.CharacterById(world.CreatedHero)!;
        Character[] friends = world.People.Where(p => p.Id != hero.Id && p.IsAlive).Take(3).ToArray();
        Assert.Equal(3, friends.Length);
        hero.Relations.Clear();
        hero.ChangeRelation(friends[0].Id, 40);
        hero.ChangeRelation(friends[1].Id, 70);
        hero.ChangeRelation(friends[2].Id, 39);

        var advisor = new ActionAdvisor(ActionCatalog.Build(world, ActionContent.LoadDirectory(RepoPaths.ContentRoot)));
        var context = new ActionContext { World = world, Actor = hero };
        int befriend = Enumerable.Range(0, advisor.Catalog.Intents.Count)
            .Single(i => advisor.Catalog.Intents[i].Id == "core:intent/befriend");

        Assert.Equal<int?>(2, ActionAdvisor.Stat(context, "friends"));
        Assert.Equal(0, advisor.Needs(context)[befriend]);

        // A deceased friend's relationship remains in the hero's history.
        friends[0].DeathDay = world.Day;
        Assert.Equal<int?>(1, ActionAdvisor.Stat(context, "friends"));
        Assert.Equal(0, advisor.Needs(context)[befriend]);

        friends[1].DeathDay = world.Day;
        Assert.Equal<int?>(0, ActionAdvisor.Stat(context, "friends"));
        Assert.Equal(30, advisor.Needs(context)[befriend]);
        Assert.Equal(40, hero.RelationWith(friends[0].Id));
        Assert.Equal(70, hero.RelationWith(friends[1].Id));

        hero.ChangeRelation(friends[2].Id, 1);
        Assert.Equal<int?>(1, ActionAdvisor.Stat(context, "friends"));
        Assert.Equal(0, advisor.Needs(context)[befriend]);
    }
}
