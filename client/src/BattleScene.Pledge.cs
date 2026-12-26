using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.KeyMap;
using Hanul.Client.Session;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;

namespace Hanul.Client;

public partial class BattleScene
{
    private FieldPledge? _fieldPledge;
    private Button? _extractButton;
    private bool _followingExtraction;
    private bool _canFollowExtraction;

    private void FocusSelectedColumn()
    {
        if (!_canFollowExtraction)
        {
            LocateSelectedSquad();
            return;
        }
        bool follow = !_followingExtraction;
        ClearBattleInspection();
        _zoomAnchor = null;
        _followingExtraction = follow;
    }

    // Extraction anchors are recomputed from the soldiers still on the field every tick.
    // Weighting them by headcount stops an empty squad from pulling the view back to the edge.
    private void FollowExtractingSquads()
    {
        if (!_followingExtraction)
            return;
        Vector2 sum = Vector2.Zero;
        int left = 0;
        if (_commandMode && CanExtractFieldSquads && !MoveTargeting)
        {
            foreach (int id in _selectedSquads)
            {
                if ((uint)id >= World.Squads.Count)
                    continue;
                Squad squad = World.Squads[id];
                if (squad.Side != LocalSide || !squad.IsFighting || squad.Order != SquadOrderKind.Extract)
                    continue;
                sum += ToPixels(squad.Anchor) * squad.Alive;
                left += squad.Alive;
            }
        }
        if (left == 0)
            _followingExtraction = false;
        else
            _commandCam = ClampToField(sum / left);
    }

    private void UpdateColumnButton(Button button, int leaving)
    {
        bool available = leaving > 0 && _commandMode && CanExtractFieldSquads && !MoveTargeting;
        if (available != _canFollowExtraction)
        {
            _canFollowExtraction = available;
            button.TooltipText = available
                ? Loc.T("철수 중인 병사들을 따라갑니다. 다시 누르거나 카메라를 움직이면 멈춥니다.")
                : Loc.T("여러 부대를 골랐다면 누를 때마다 다음 부대를 봅니다.");
        }
        string text = available
            ? _followingExtraction ? Loc.F("추적 중  {0}명 남음", leaving) : Loc.T("철수 대열 따라가기")
            : Loc.T("선택 부대 보기");
        if (button.Text != text)
            button.Text = text;
    }

    private bool CanExtractFieldSquads =>
        (_fieldPledge is not null || CampaignHandoff.Run?.Hero is { IsAlive: true, Army: >= 0 } hero
            && CampaignHandoff.ArmyOnSide(LocalSide) is { } own && own.Id == hero.Army && own.General == hero.Id)
        && _session is LocalBattleSession { Ready: true, AcceptsInput: true }
        && !World.IsSiege && !World.IsOver && CampaignHandoff.Active
        && CampaignHandoff.Battle is { } battle && !CampaignHandoff.Run!.World.IsSea(battle.Region);

    private HBoxContainer BuildExtractionRow(Label hint)
    {
        var row = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        hint.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(hint);
        _extractButton = HotkeyButtons.ForId("battle.extract");
        _extractButton.Name = "ExtractSelectedSquads";
        _extractButton.TooltipText = string.Join('\n',
            $"{_extractButton.Text}  [{Hotkeys.Caption("battle.extract")}]",
            Loc.T("선택한 편대가 아군 후방 끝에 닿으면 살아서 전장을 떠납니다."),
            Loc.T("이동 중에도 공격받으며 다른 명령을 내리면 이탈을 취소합니다."),
            Loc.T("아군이 모두 이탈하면 패배합니다."));
        row.AddChild(_extractButton);
        return row;
    }

    private void BuildPledgeHud(CanvasLayer layer)
    {
        if (!CampaignHandoff.Active || CampaignHandoff.Run is not { } run || CampaignHandoff.Battle is not { } battle
            || run.PledgeFor(battle) is not { } choice
            || CampaignHandoff.ArmyOnSide(CampaignHandoff.PlayerSide) is not { } army || army.Id != choice.Army
            || run.World.PledgeFor(battle, choice) is not { } offer)
            return;

        // Leave the balance plate and order toast in the centre and the command column below this seal.
        Panel panel = Widgets.Panel("panel_glass", new Vector2(455, 3), new Vector2(182, 40));
        panel.Name = "BattlePledge";
        layer.AddChild(panel);
        panel.AddChild(new TextureRect
        {
            Texture = UiKit.Icon("seal"), Position = new Vector2(7, 5), MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        bool home = choice.Kind == BattlePledge.Homecoming;
        panel.AddChild(Widgets.Text(home ? Loc.T("생환 군령") : Loc.T("승전 군령"), TextStyle.Small,
            new Vector2(19, 4), new Vector2(74, 12), UiPalette.GoldHi));
        if (offer.Witness >= 0 && run.World.CharacterById(offer.Witness) is { } witness)
        {
            var name = Widgets.Text(Loc.F("증인  {0}", witness.Shown()), TextStyle.Small,
                new Vector2(77, 4), new Vector2(96, 12), UiPalette.CreamLo, HorizontalAlignment.Right);
            name.CustomMinimumSize = Vector2.Zero;
            name.ClipText = true;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            panel.AddChild(name);
        }
        Label status = Widgets.Text(string.Empty, TextStyle.Overlay, new Vector2(7, 17), new Vector2(168, 12));
        status.ClipText = true;
        panel.AddChild(status);
        var track = new ColorRect
        {
            Position = new Vector2(7, 31), Size = new Vector2(168, 3),
            Color = UiPalette.PanelHi, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        panel.AddChild(track);
        var fill = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore };
        track.AddChild(fill);
        if (home)
        {
            track.AddChild(new ColorRect
            {
                Position = new Vector2(Mathf.Round((track.Size.X - 1) * offer.Required / offer.Deployed), -2),
                Size = new Vector2(1, 7), Color = UiPalette.GoldHi, MouseFilter = Control.MouseFilterEnum.Ignore,
            });
        }
        _fieldPledge = new FieldPledge(home, offer, army.Squads.Count, status, fill);
    }

    private sealed class FieldPledge(bool home, PledgeOffer offer, int squadCount, Label status, ColorRect fill)
    {
        private int _lastTick = -1;
        private int _lastCount = -1;

        public void Update(BattleWorld world, int side)
        {
            if (_lastTick == world.Tick)
                return;
            _lastTick = world.Tick;
            int count = 0;
            // CampaignBattles appends borrowed garrison squads after the commander's own roster.
            // Survivors includes everyone who fled alive. Only the result decides a victory pledge.
            for (int i = 0, own = 0; i < world.Squads.Count && own < squadCount; i++)
            {
                Squad squad = world.Squads[i];
                if (squad.Side != side)
                    continue;
                own++;
                count += home ? squad.Survivors : squad.IsFighting ? 1 : 0;
            }
            if (_lastCount == count)
                return;
            _lastCount = count;
            bool shortfall = home && count < offer.Required;
            status.Text = home
                ? Loc.F("생존 {0}명    목표 {1}명 이상", count, offer.Required)
                : Loc.F("승리 필요    교전 가능 편대 {0}/{1}", count, squadCount);
            status.AddThemeColorOverride("font_color", shortfall ? UiPalette.Vermilion.Lightened(0.32f) : UiPalette.Cream);
            fill.Color = shortfall ? UiPalette.Vermilion : home ? UiPalette.Jade : UiPalette.Gold;
            fill.Size = new Vector2(Mathf.Round(168f * count / (home ? offer.Deployed : squadCount)), 3);
        }

        public string Verdict(bool won)
        {
            if (!home)
                return won ? Loc.T("승전 군령을 지켰습니다") : Loc.T("승전 군령을 어겼습니다");
            return _lastCount >= offer.Required
                ? Loc.F("생환 군령 달성  {0}명 생환, 목표 {1}명", _lastCount, offer.Required)
                : Loc.F("생환 군령 미달  {0}명 생환, 목표 {1}명", _lastCount, offer.Required);
        }
    }
}
