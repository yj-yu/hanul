using Godot;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private string? _firstWalkCaption;

    // Only the first arrival of a newly chosen hero. A suggested walk must
    // leave the decision to enter (or trade at the stall) to the player.
    internal void BeginFirstWalk()
    {
        if (!CanOpenTownGuide || _plan is null || _run?.Hero is not { IsAlive: true } hero || _walkPath.Count != 0)
            return;

        string[] venues = hero.Post switch
        {
            CharacterPost.Ruler or CharacterPost.Governor or CharacterPost.General or CharacterPost.Courtier
                => ["office", "barracks", "market", "tavern"],
            CharacterPost.Captain => ["barracks", "yard", "market", "tavern"],
            CharacterPost.Chief => ["alley", "tavern", "market"],
            _ => ["market", "tavern", "yard"],
        };
        foreach (string venue in venues)
        {
            if (!WalkInFromGate(venue, meetKeeper: false)) continue;
            string name = LifeText.Venue(venue);
            _firstWalkCaption = Loc.IsEnglish
                ? $"E Stop  ·  Walking to {name}"
                : $"E 멈춤  ·  {name} 가는 길";
            return;
        }
    }

    private bool ShowFirstWalk()
    {
        if (_firstWalkCaption is not { } caption || !_walkingToPlaza || !CanOpenTownGuide || _walkPath.Count == 0)
            return false;
        ShowTownAction(caption, ToView(_hero) + Vector2.Down * 9f, below: true);
        return true;
    }

    private void ResetFirstWalk() => _firstWalkCaption = null;
}
