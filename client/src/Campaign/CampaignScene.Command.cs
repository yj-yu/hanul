using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Sense;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>The scene's side of the command bar: building it, opening it, and doing what the chosen line points at.</summary>
public partial class CampaignScene
{
    private CommandBar? _commandBar;

    private void BuildCommandBar(CanvasLayer layer)
    {
        _commandBar = new CommandBar();
        layer.AddChild(_commandBar);
        _commandBar.Chosen += TakeCommand;
    }

    private void OpenCommandBar()
    {
        if (_run is null || _commandBar is null)
        {
            return;
        }

        _actionMenu?.Close();
        _hudView?.CloseMenu();
        _commandBar.Open(_run);
    }

    private void TakeCommand(CommandHit hit)
    {
        if (_run is null)
        {
            return;
        }

        if (hit.Option is { } option)
        {
            CampaignRun.ActionExecution result = _run.RunAction(option);
            if (result.Blocked)
            {
                _commandBar?.RestoreAfterFailure(result.Message);
            }
            else if (result.Retirement is { } retirement)
            {
                OpenRetirementReview(retirement);
            }
            else if (result.Hotkey is { } hotkey)
            {
                ChooseMapCommand(hotkey);
            }
            else if (!result.AlreadyNoted)
            {
                _run.Note(result.Message);
            }

            return;
        }

        if (hit.Entry is not { } entry)
        {
            return;
        }

        int handle = int.TryParse(entry.Handle, out int n) ? n : -1;
        switch (entry.Kind)
        {
            case MeaningKind.Menu:
                ChooseMapCommand(entry.Handle);
                break;
            case MeaningKind.Place:
                OpenRoadMap(handle);
                break;
            case MeaningKind.Lore:
                OpenCodex(handle);
                break;
            case MeaningKind.Book when _run.World.BooksOf(_run.HeroId).Contains(handle):
                _books?.OpenBook(_run, handle);
                GameAudio.Play("bookOpen", -8f, 100);
                break;
            case MeaningKind.Person when _run.World.CharacterById(handle) is { IsAlive: true } person:
                if (_run.HeroMode)
                {
                    TakeHeroPersonCommand(person);
                    break;
                }

                int where = _run.World.LocationOf(person);
                LookAtRegion(where);
                if (_run.Actor is { } actor && where >= 0 && where == _run.World.LocationOf(actor))
                {
                    OpenActionMenu(person.Id);
                }
                else
                {
                    _run.Note(Loc.F("{0} {1}에 있다.", PeopleText.Topic(person.Shown()), _run.RegionName(where)));
                }

                break;
        }
    }

    private bool OpenJournalGuideTrail(int guideId)
    {
        if (_run is not { Hero: { IsAlive: true } hero } run || World.CharacterById(guideId) is not { IsAlive: true } guide
            || run.ContactWith(hero, guide) != CampaignRun.PersonContact.Away
            || !World.UnfinishedRoadDirections(hero).Any(note => note.Site == guideId)
            || run.PersonTrailFor(hero, guideId, run.StationaryTownOf(hero)) is not { } trail)
            return false;

        string clue = run.PersonTrailText(trail);
        string reason = Loc.F("{0}의 행방 단서. {1}", guide.Shown(), clue);
        OpenRoadMap(trail.Region);
        if (_peoplePanel?.OpenRoadDestination(run, trail.Region, reason: reason) != true)
            run.Note(reason);
        return true;
    }

    private void TakeHeroPersonCommand(Character person)
    {
        CampaignRun run = _run!;
        if (run.Actor is not { IsAlive: true } actor)
        {
            return;
        }

        int here = run.InFields?.Invoke() == true ? -1 : run.StationaryTownOf(actor);
        var contact = run.ContactWith(actor, person);
        if (contact != CampaignRun.PersonContact.Away)
        {
            if (contact == CampaignRun.PersonContact.Town)
            {
                LookAtRegion(here);
            }
            OpenActionMenu(person.Id);
            return;
        }

        string name = person.Shown();
        if (run.PersonTrailFor(actor, person.Id, here) is not { } clue)
        {
            run.Note(Loc.F("{0}의 행방을 알 수 없다. 주막에서 소식을 들어 보자.", name));
            return;
        }

        OpenRoadMap(clue.Region);
        string date = run.DayOf(clue.Day * CampaignWorld.TicksPerDay);
        string town = run.RegionName(clue.Region);
        run.Note(clue.Source switch
        {
            CampaignRun.PersonTrailSource.MetInTown => Loc.F("{0}, 마지막으로 만난 곳 {1} ({2})", name, town, date),
            CampaignRun.PersonTrailSource.HouseMediation => Loc.F("{0}과 중재를 받은 곳 {1} ({2})", name, town, date),
            CampaignRun.PersonTrailSource.RoadGreeting => Loc.F("{0}, 길에서 {1}로 간다고 했다 ({2})", name, town, date),
            CampaignRun.PersonTrailSource.RoadDirections => Loc.F("{0}의 행방 단서. {1}", name, run.RoadGuideTrailText(clue)),
            _ => Loc.F("{0}, {1} 방문 소문 ({2}, {3}에서 들음)", name, town, date, run.RegionName(clue.HeardIn)),
        });
    }
}
