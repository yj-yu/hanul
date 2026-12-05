using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private Panel? _battleReviewNotice;
    private Label? _battleReviewLabel;
    private Tween? _battleReviewFade;

    private void PresentPlayerBattleReview(CampaignRun run)
    {
        if (run.AwaitingBattle is not null || run.TakeBattleReview() is not { } review)
            return;

        // Succession already placed the camera on the new protagonist.
        if (run.HeroMode && review.Commander != run.HeroId)
            return;

        FocusPlayerBattleReview(run, review);
        ShowBattleReviewNotice(BattleReviewText(run, review));
    }

    private void ShowBattleReviewNotice(string text)
    {
        if (_hudView is null)
            return;

        if (_battleReviewNotice is null)
        {
            _battleReviewNotice = Widgets.Panel("panel_glass", Vector2.Zero, new Vector2(1, 22));
            _battleReviewNotice.MouseFilter = Control.MouseFilterEnum.Ignore;
            _hudView.AddChild(_battleReviewNotice);
            _battleReviewLabel = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(6, 1), new Vector2(1, 20),
                UiPalette.GoldHi, HorizontalAlignment.Center);
            _battleReviewLabel.Name = "CampaignBattleReviewNotice";
            _battleReviewLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _battleReviewLabel.VerticalAlignment = VerticalAlignment.Center;
            _battleReviewLabel.ClipText = true;
            _battleReviewNotice.AddChild(_battleReviewLabel);
        }

        Label label = _battleReviewLabel!;
        label.Text = text;
        Font font = label.GetThemeFont("font");
        float width = Mathf.Clamp(Mathf.Ceil(font.GetStringSize(text, fontSize: label.GetThemeFontSize("font_size")).X) + 18f,
            120f, MapFrame.Size.X - 24f);
        _battleReviewNotice.Position = new Vector2(Mathf.Round(MapFrame.GetCenter().X - width / 2f), MapFrame.End.Y + 5f);
        _battleReviewNotice.Size = new Vector2(width, 22);
        label.Size = new Vector2(width - 12, 20);
        _battleReviewFade?.Kill();
        _battleReviewNotice.Modulate = Colors.White;
        _battleReviewNotice.Show();
        _battleReviewFade = _battleReviewNotice.CreateTween();
        _battleReviewFade.TweenInterval(6);
        _battleReviewFade.TweenProperty(_battleReviewNotice, "modulate:a", 0f, 0.2);
        _battleReviewFade.TweenCallback(Callable.From(_battleReviewNotice.Hide));
    }

    private static string BattleReviewText(CampaignRun run, PlayerBattleReview review)
    {
        string result = review.WinningArmy < 0 ? Loc.T("무승부")
            : review.WinningArmy == review.Army ? Loc.T("승리") : Loc.T("패배");
        string summary = Loc.F("{0} 전투 {1}, 병력 {2} → {3}", run.RegionName(review.Region), result, review.Deployed, review.Remaining);
        if (run.World.CharacterById(review.Commander) is { } commander)
        {
            if (!commander.IsAlive)
                return $"{summary}, {Loc.F("{0} 사망", commander.Shown())}";
            if (commander.Post == CharacterPost.Prisoner)
                return $"{summary}, {Loc.F("{0} 포로", commander.Shown())}";
            if (review.Remaining == 0)
            {
                int where = run.World.LocationOf(commander);
                if (where >= 0)
                    return $"{summary}, {Loc.F("{0} 생환, 현재 {1}", commander.Shown(), run.RegionName(where))}";
            }
        }

        if (review.RetreatTo >= 0 && run.World.ArmyById(review.Army) is { IsAlive: true } army)
        {
            string refuge = run.RegionName(review.RetreatTo);
            string retreat = army.Node == review.RetreatTo ? Loc.F("{0}에 도착", refuge) : Loc.F("{0} 쪽으로 후퇴", refuge);
            return $"{summary}, {retreat}";
        }

        return summary;
    }

    private void FocusPlayerBattleReview(CampaignRun run, PlayerBattleReview review)
    {
        if (_run != run || run.AwaitingBattle is not null)
            return;

        CancelMarchWaypoint();
        if (run.World.ArmyById(review.Army) is { IsAlive: true } army && run.Commands(army))
        {
            LookAtRegion(run.World.RegionOf(army));
            if (army.Node < 0 && (uint)army.EdgeFrom < (uint)_regionPixels.Length && (uint)army.EdgeTo < (uint)_regionPixels.Length)
            {
                _camera = MapTravelPoint(army.EdgeFrom, army.EdgeTo, ArmyLinkProgress(army));
                ClampCamera();
            }

            _selectedArmy = army.Id;
            return;
        }

        _selectedArmy = -1;
        int place = run.World.CharacterById(review.Commander) is { IsAlive: true } commander
            ? run.World.LocationOf(commander) : -1;
        LookAtRegion(place >= 0 ? place : review.Region);
    }
}
