using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DojoScreen? _dojos;
    private DoorCard? _trainingDeparture;

    private void CreateDojos(CanvasLayer layer)
    {
        _dojos = new DojoScreen();
        _dojos.RoadRequested += (region, hall, technique) => _run is { } run && _peoplePanel?.OpenRoadDestination(run,
            region, reason: Loc.F("{0} 수련 살펴보기", hall.Names.Local()), school: hall.Id, trainingTechnique: technique) == true;
        _dojos.TechniqueReviewRequested += skill =>
        {
            if (_run is not { Hero: { IsAlive: true } hero, AwaitingBattle: null, AutoResolvingBattle: null } run
                || _town is null || run.StationaryTownOf(hero) < 0)
                return;
            _dojos.Close();
            _town.OpenGeneralTechnique(run, skill: skill);
            GameAudio.Play("bookOpen", -8f, 100);
        };
        layer.AddChild(_dojos);
    }

    private void OpenDojos() => OpenDojos(preferred: null);

    private void OpenDojos(Ability? preferred, ContentId? school = null, string? technique = null)
    {
        if (_dojos is null || _run?.Hero is not { IsAlive: true })
        {
            return;
        }
        if (_dojos.Visible)
        {
            _dojos.Close();
            return;
        }
        _peoplePanel?.Close();
        _goals?.Close();
        _faith?.Close();
        _court?.Close();
        _realm?.Close();
        _city?.Close();
        _explorePanel?.DismissArrival();
        _dojos.Open(_run, preferred, school, technique);
        GameAudio.Play("bookOpen", -8f, 100);
    }

    private void OpenTrainingDeparture(DojoCourse course, int destination, Func<bool> submit, Action? afterSubmit)
    {
        if (_run is not { AwaitingBattle: null, AutoResolvingBattle: null } run
            || run.Hero?.Id != course.Hero || _trainingDeparture is { IsOpen: true })
        {
            return;
        }

        if (_trainingDeparture is null)
        {
            var layer = new CanvasLayer { Layer = 20 };
            AddChild(layer);
            var shield = new ColorRect
            {
                Size = new Vector2(ViewWidth, ViewHeight), Color = new Color(UiPalette.Void, 0.58f),
                MouseFilter = Control.MouseFilterEnum.Stop, Visible = false,
            };
            layer.AddChild(shield);
            _trainingDeparture = new DoorCard
            {
                Name = "TrainingDeparture", Position = new Vector2((ViewWidth - 320f) / 2, 72f), SelectOnHover = false,
            };
            shield.AddChild(_trainingDeparture);
            _trainingDeparture.Closed += () =>
            {
                shield.Hide();
                _run?.Time.Release(ClockHold.TrainingDeparture);
            };
        }

        DoorCard review = _trainingDeparture;
        string school = run.World.DojoIndexOf(course.Dojo) is >= 0 and var hall
            ? run.World.DojoDefs[hall].Names.Local() : run.RegionName(course.Region);
        string title = Loc.T("수련 중에 출발");
        string body = Loc.F("{0} 수련이 {1}일 남았습니다.", school, Math.Max(0, course.DueDay - run.World.Day))
            + "\n" + Loc.F("{0} 방면으로 떠나면 수련이 중단됩니다.", run.RegionName(destination));
        DoorChoice[] choices =
        [
            new(Loc.T("수련 계속하기"), null, review.Close, KeepOpen: true),
            new(Loc.T("수련을 중단하고 출발"), null, () =>
            {
                if (ReferenceEquals(_run, run) && submit())
                {
                    review.Close();
                    afterSubmit?.Invoke();
                }
                else
                {
                    review.Notice(Loc.T("출발할 수 있는지 다시 확인하세요."));
                }
            }, KeepOpen: true),
        ];

        GetViewport().GuiGetFocusOwner()?.ReleaseFocus();
        _explorePanel?.DismissArrival();
        run.Time.Hold(ClockHold.TrainingDeparture);
        review.GetParent<Control>().Show();
        review.Open(() => (title, body, choices));
    }

    private NextUpDojoVisit? PlannedSchoolHere(CampaignRun run, Character hero)
    {
        if (run.DojoVisit is not { } visit || !NextUpDojoVisit.CanOffer(visit, hero.Id,
            run.StationaryTownOf(hero), CanUseLocalInteractionFromNextUp,
            run.AwaitingBattle is not null, run.AutoResolvingBattle is not null,
            World.CourseOf(hero.Id) is not null))
        {
            return null;
        }

        int dojo = World.DojoIndexOf(visit.School);
        return NextUpDojoVisit.Available(visit, dojo >= 0 && World.DojosAt(visit.Region).Contains(dojo) ? dojo : -1);
    }
}
