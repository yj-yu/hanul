using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private const float BattleReviewHeight = 23f;
    private const float BattleReviewControlsWidth = 96f;
    private const float BattleReviewButtonWidth = 18f;
    private Panel? _battleReviewNotice;
    private Label? _battleReviewLabel;
    private Button? _battleReviewPrevious;
    private Button? _battleReviewNext;
    private Button? _battleReviewClose;
    private Button? _battleReviewOrders;
    private Label? _battleReviewPage;
    private Tween? _battleReviewFade;
    private SavedBattleReview[] _shownBattleReviews = [];
    private int _battleReviewIndex;
    private bool _hideBattleReviewsOnResume;

    private void PresentPlayerBattleReview(CampaignRun run)
    {
        if (run.AwaitingBattle is not null || run.AutoResolvingBattle is not null)
        {
            HideBattleReviewNotice();
            return;
        }

        SavedBattleReview[] reports = run.TakeBattleReviews();
        if (reports.Length == 0)
        {
            if (_battleReviewNotice is { Visible: true } && _battleReviewClose is { Visible: true }
                && ((run.Time.Running && _hideBattleReviewsOnResume)
                    || run.World.Tick - _shownBattleReviews[^1].Tick > SavedBattleReview.Lifetime))
            {
                HideBattleReviewNotice();
            }
            return;
        }

        _shownBattleReviews = reports;
        _hideBattleReviewsOnResume = true;
        ShowBattleReview(run, 0, automatic: true);
    }

    private void OpenBattleReview(CampaignRun run, SavedBattleReview review)
    {
        if (_run != run || run.AwaitingBattle is not null || run.AutoResolvingBattle is not null)
            return;

        int index = Array.IndexOf(_shownBattleReviews, review);
        if (index < 0)
        {
            SavedBattleReview[] group = run.RecentBattleReviews.Where(item => item.Tick == review.Tick).Reverse().ToArray();
            index = Array.IndexOf(group, review);
            if (index < 0)
                return;
            _shownBattleReviews = group;
        }

        _hideBattleReviewsOnResume = run.Time.PlayerPaused;
        ShowBattleReview(run, index, automatic: false);
    }

    private void MoveBattleReview(int offset)
    {
        int index = _battleReviewIndex + offset;
        if (_run is { AwaitingBattle: null, AutoResolvingBattle: null } run && (uint)index < _shownBattleReviews.Length)
            ShowBattleReview(run, index, automatic: false);
    }

    private void ShowBattleReview(CampaignRun run, int index, bool automatic)
    {
        if (_hudView is null)
            return;

        SavedBattleReview review = _shownBattleReviews[index];
        // Succession already placed the camera on the new protagonist.
        if (!automatic || !run.HeroMode || review.Commander == run.HeroId)
            FocusPlayerBattleReview(run, review);

        if (_battleReviewNotice is null)
            BuildBattleReviewNotice();

        _battleReviewIndex = index;
        bool multiple = _shownBattleReviews.Length > 1;
        string text = BattleReviewText(run, review);
        Label label = _battleReviewLabel!;
        label.Text = text;
        label.TooltipText = JoinHint(text, BattleWoundText(review), TechniqueReviewText(review));
        label.HorizontalAlignment = multiple ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        Font font = label.GetThemeFont("font");
        int fontSize = label.GetThemeFontSize("font_size");
        bool hasOrders = CanReviewPostbattleOrders(run, review);
        bool hasActions = hasOrders || review.HasRecentTechniqueUse(run.World.Tick);
        Button orders = _battleReviewOrders!;
        orders.Text = hasOrders ? Loc.T("전투 뒤 명령") : Loc.T("기술 사용 기록");
        float ordersWidth = hasActions ? Mathf.Ceil(orders.GetMinimumSize().X) + 6f : 0f;
        const float closeWidth = BattleReviewButtonWidth + 6f;
        float longest = multiple
            ? _shownBattleReviews.Max(item => font.GetStringSize(BattleReviewText(run, item), fontSize: fontSize).X)
            : font.GetStringSize(text, fontSize: fontSize).X;
        float navWidth = multiple ? BattleReviewControlsWidth : hasActions ? closeWidth : 0f;
        float controls = ordersWidth + navWidth;
        float width = Mathf.Clamp(Mathf.Ceil(longest) + 18f + controls, 120f, MapFrame.Size.X - 24f);
        _battleReviewNotice!.Position = new Vector2(Mathf.Round(MapFrame.GetCenter().X - width / 2f), MapFrame.End.Y + 5f);
        _battleReviewNotice.Size = new Vector2(width, BattleReviewHeight);
        label.Size = new Vector2(width - 12f - controls, BattleReviewHeight - 2f);

        orders.Visible = hasActions;
        orders.Position = new Vector2(width - controls, 3f);
        orders.Size = new Vector2(ordersWidth - 4f, 17f);
        float nav = width - navWidth;
        _battleReviewPrevious!.Position = new Vector2(nav, 3f);
        _battleReviewPage!.Position = new Vector2(nav + 19f, 3f);
        _battleReviewNext!.Position = new Vector2(nav + 50f, 3f);
        _battleReviewClose!.Position = new Vector2(multiple ? nav + 72f : nav, 3f);
        _battleReviewPrevious.Visible = _battleReviewNext.Visible = _battleReviewPage.Visible = multiple;
        _battleReviewClose.Visible = multiple || hasActions;
        _battleReviewPrevious.Disabled = index == 0;
        _battleReviewNext.Disabled = index == _shownBattleReviews.Length - 1;
        _battleReviewPage.Text = $"{index + 1} / {_shownBattleReviews.Length}";

        _battleReviewFade?.Kill();
        _battleReviewNotice.Modulate = Colors.White;
        _battleReviewNotice.Show();
        if (!multiple && !hasActions)
        {
            _battleReviewFade = _battleReviewNotice.CreateTween();
            _battleReviewFade.TweenInterval(6);
            _battleReviewFade.TweenProperty(_battleReviewNotice, "modulate:a", 0f, 0.2);
            _battleReviewFade.TweenCallback(Callable.From(_battleReviewNotice.Hide));
        }
    }

    private static bool CanReviewPostbattleOrders(CampaignRun run, SavedBattleReview review) =>
        run.World.ArmyById(review.Army) is { } army && run.CanReadArmySupplyLine(army)
        && (review.Wounds.HasValue || army.Fatigue.Sign > 0 || run.QuoteBattlePursuit(review) is not null || run.WithdrawingArmy(review) is not null
            || run.QuoteSpoilsRations(army) is not null
            || run.CanShareArmySpoils(army) || review.TechniqueUses.Count > 0);

    private static string TechniqueReviewText(SavedBattleReview review) =>
        string.Join('\n', review.TechniqueUses.Select(use =>
            Loc.F("{0}, {1}", Loc.Of(use.Names), TechniqueUseText(use))));

    private (string, string, IReadOnlyList<DoorChoice>) TechniqueReviewChoices(CampaignRun run, DoorCard card, SavedBattleReview review)
    {
        var choices = new List<DoorChoice>();
        foreach (var option in run.BattlePracticeOptions(review).OrderByDescending(item => item.Use.Casts - item.Use.EffectiveCasts)
            .ThenBy(item => item.Training.NextPractice - item.Training.Practice))
        {
            if (!option.CanPractiseHere && !CanTravelToBattlePractice(run, option.Training))
                continue;

            string name = Loc.Of(option.Use.Names);
            string caption = option.Use.Casts > option.Use.EffectiveCasts
                ? Loc.F("{0} 보완 수련", name)
                : Loc.F("{0} 숙련 높이기", name);
            string hint = TechniqueUseText(option.Use) + "\n" + GeneralSkillText.MasteryProgress(option.Training);
            choices.Add(new DoorChoice(caption, null,
                () => card.Open(() => BattlePracticeChoices(run, card, review, option.Use.Skill)), KeepOpen: true, Hint: hint));
        }

        choices.Add(CanReviewPostbattleOrders(run, review)
            ? new DoorChoice(Loc.T("전투 뒤 명령으로"), null, () => card.Open(SupplyLineChoices), KeepOpen: true)
            : new DoorChoice(Loc.T("닫기"), null, card.Close));
        return (Loc.T("기술 사용 기록"), TechniqueReviewText(review), choices);
    }

    private bool CanTravelToBattlePractice(CampaignRun run, GeneralTraining training) =>
        run.Hero is { } hero && (_town?.TrainingJourneys(run, hero, training).Count > 0
            || run.BattlePracticeSchools(hero, training).Any());

    private (string, string, IReadOnlyList<DoorChoice>) BattlePracticeChoices(CampaignRun run, DoorCard card,
        SavedBattleReview review, string skill)
    {
        if (_run != run || _supplyLineBattle != review
            || run.BattlePracticeOptions(review).FirstOrDefault(item => item.Use.Skill == skill) is not { Training: not null } option)
            return TechniqueReviewChoices(run, card, review);

        var choices = new List<DoorChoice>();
        foreach (LocalTechniquePractice offer in option.Lessons)
        {
            string place = offer.Lesson?.Names.Local() ?? offer.Hall!.Names.Local();
            string duration = offer.Lesson is not null ? Loc.F("{0}시간", offer.Duration) : Loc.F("{0}일", offer.Duration);
            string price = offer.Cost > 0 ? Loc.F("은 {0}", offer.Cost) : Loc.T("무료");
            string hint = JoinHint(
                Loc.F("{0}, {1}, {2}", duration, price, GeneralSkillText.PracticeResult(option.Training, offer.Progress)),
                offer.CheckChance is int chance ? Loc.F("성공 확률 {0}%", chance) : string.Empty,
                offer.Hall is { } hall && offer.AbilityGain > 0
                    ? Loc.F("{0} +{1}", LifeText.AbilityName(hall.Ability), offer.AbilityGain) : string.Empty,
                GeneralSkillText.NextMasteryEffects(option.Training));
            choices.Add(new DoorChoice(place, null, () => OpenBattlePractice(run, card, review, skill, offer), KeepOpen: true, Hint: hint));
        }
        if (CanTravelToBattlePractice(run, option.Training))
        {
            choices.Add(new DoorChoice(Loc.T("다른 고을 수련 찾기"), null,
                () => card.Open(() => BattleTrainingJourneyChoices(run, card, review, skill)), KeepOpen: true,
                Hint: Loc.T("다른 고을의 수련처와 걸리는 시간을 비교합니다.")));
        }
        choices.Add(new DoorChoice(Loc.T("기술 사용 기록"), null,
            () => card.Open(() => TechniqueReviewChoices(run, card, review)), KeepOpen: true));

        string body = TechniqueUseText(option.Use) + "\n" + GeneralSkillText.MasteryProgress(option.Training);
        return (Loc.Of(option.Use.Names), body, choices);
    }

    private void OpenBattlePractice(CampaignRun run, DoorCard card, SavedBattleReview review, string skill, LocalTechniquePractice offer)
    {
        if (_run != run || _supplyLineBattle != review
            || run.BattlePracticeOptions(review).FirstOrDefault(item => item.Use.Skill == skill) is not { CanPractiseHere: true } option
            || !option.Lessons.Contains(offer))
        {
            card.Open(() => BattlePracticeChoices(run, card, review, skill));
            return;
        }

        if (offer.Hall is { } hall)
        {
            card.Close();
            OpenDojos(preferred: null, school: hall.Id, technique: option.Training.Signature.Id);
        }
        else if (offer.Lesson is { } lesson && _town is { } town)
        {
            card.Close();
            town.OpenBattlePractice(run, option.Training, lesson);
        }
    }

    private (string, string, IReadOnlyList<DoorChoice>) BattleTrainingJourneyChoices(CampaignRun run, DoorCard card,
        SavedBattleReview review, string skill)
    {
        var roads = new List<(bool AtDojo, bool Affordable, long Completion, int Town, DoorChoice Choice)>();
        if (_run == run && _supplyLineBattle == review && run.Hero is { } hero && _town is { } town
            && run.BattlePracticeOptions(review).FirstOrDefault(item => item.Use.Skill == skill) is { Training: not null } option)
        {
            foreach (TownPanel.TrainingJourney journey in town.TrainingJourneys(run, hero, option.Training))
            {
                DoorChoice choice = TownPanel.TrainingJourneyChoice(run, hero, option.Training, journey,
                    () => OpenBattleTrainingRoad(run, card, review, skill, journey));
                roads.Add((false, journey.FastRouteShortfall(hero.Silver) == 0, journey.CompletionTicks, journey.Town, choice));
            }

            foreach (DojoJourney school in run.BattlePracticeSchools(hero, option.Training))
            {
                var hall = run.World.DojoDefs[school.Dojo];
                int days = CampaignWorld.DojoDays(hero, hall);
                int fee = CampaignWorld.DojoFee(hero, hall);
                long completion = school.TravelTicks + (long)days * CampaignWorld.TicksPerDay;
                int points = run.World.DojoPracticeOf(hero, hall)!.Value.Points;
                var preview = new TechniquePracticePreview(option.Training.Practice, option.Training.NextPractice, points, points);
                string caption = Loc.F("{0}, {1}", run.RegionName(school.Region), hall.Names.Local());
                string hint = Loc.F("이동 약 {0}시간, 수련 {1}일, 은 {2}", school.TravelHours, days, fee)
                    + "\n" + GeneralSkillText.PracticeResult(option.Training, preview);
                if (fee > hero.Silver)
                    hint += "\n" + Loc.F("수련에 은 {0} 부족", fee - hero.Silver);
                var choice = new DoorChoice(caption, null, () => OpenBattleSchoolRoad(run, card, review, skill, school), hint);
                roads.Add((true, fee <= hero.Silver, completion, school.Region, choice));
            }
        }

        var ranked = roads.OrderByDescending(road => road.Affordable).ThenBy(road => road.Completion).ThenBy(road => road.Town).ToArray();
        var represented = ranked.DistinctBy(road => road.AtDojo).Concat(ranked).Distinct().Take(DoorCard.MaxChoices - 1).ToHashSet();
        var choices = ranked.Where(represented.Contains).Select(road => road.Choice).ToList();
        string body = choices.Count > 0 ? Loc.T("수련을 마치기까지 걸리는 시간과 예상 진척을 비교하세요.")
            : Loc.T("지금 알려진 길로 갈 수 있는 수련처가 없다.");
        choices.Add(new DoorChoice(Loc.T("수련 방법으로"), null, () => card.Open(() => BattlePracticeChoices(run, card, review, skill)), KeepOpen: true));
        return (Loc.T("다른 고을 수련"), body, choices);
    }

    private void OpenBattleTrainingRoad(CampaignRun run, DoorCard card, SavedBattleReview review, string skill,
        TownPanel.TrainingJourney shown)
    {
        if (_run != run || _supplyLineBattle != review || run.Hero is not { } hero || _town is not { } town
            || run.BattlePracticeOptions(review).FirstOrDefault(item => item.Use.Skill == skill) is not { Training: not null } option
            || !town.TrainingJourneys(run, hero, option.Training).Any(journey => journey.Town == shown.Town && journey.Activity.Id == shown.Activity.Id))
            return;

        string purpose = Loc.F("{0} 수련", Loc.Of(option.Use.Names));
        string reason = Loc.F("{0}, {1}", purpose, shown.Activity.Names.Local());
        if (_peoplePanel?.OpenRoadDestination(run, shown.Town, reason: reason, trainingActivity: shown.Activity.Id) == true)
            card.Close();
    }

    private void OpenBattleSchoolRoad(CampaignRun run, DoorCard card, SavedBattleReview review, string skill, DojoJourney shown)
    {
        if (_run != run || _supplyLineBattle != review || run.Hero is not { } hero
            || run.BattlePracticeOptions(review).FirstOrDefault(item => item.Use.Skill == skill) is not { Training: not null } option
            || !run.BattlePracticeSchools(hero, option.Training).Any(school => school.Region == shown.Region && school.Dojo == shown.Dojo))
            return;

        var hall = run.World.DojoDefs[shown.Dojo];
        string purpose = Loc.F("{0} 수련", Loc.Of(option.Use.Names));
        string reason = Loc.F("{0}, {1}", purpose, hall.Names.Local());
        if (_peoplePanel?.OpenRoadDestination(run, shown.Region, reason: reason, school: hall.Id) == true)
            card.Close();
    }

    private static string TechniqueUseText(BattleTechniqueUse use)
    {
        if (use.Casts == 0)
            return Loc.T("사용하지 않음");

        string result = Loc.F("유효 {0}/{1}회", use.EffectiveCasts, use.Casts);
        if (use.DecisiveCasts > 0)
            result = Loc.F("{0}, 결정적 효과 {1}회", result, use.DecisiveCasts);

        BattleTechniqueEffects effects = use.Effects;
        var details = new List<string>(4);
        if (effects.Treated > 0)
            details.Add(Loc.F("치료 {0}건", effects.Treated));
        if (effects.SevereWoundsCleared > 0)
            details.Add(Loc.F("중상 회복 {0}건", effects.SevereWoundsCleared));
        if (effects.SoldiersHit > 0)
            details.Add(Loc.F("병사 타격 {0}건", effects.SoldiersHit));
        if (effects.CommandersHit > 0)
            details.Add(Loc.F("장수 타격 {0}건", effects.CommandersHit));
        if (effects.Steadied > 0)
            details.Add(Loc.F("동요한 부대를 안정시킨 횟수 {0}회", effects.Steadied));
        if (effects.WaveringCrossings > 0)
            details.Add(Loc.F("적을 동요시킨 횟수 {0}회", effects.WaveringCrossings));
        if (effects.RoutCrossings > 0)
            details.Add(Loc.F("적 사기를 패주 기준 아래로 낮춘 횟수 {0}회", effects.RoutCrossings));
        if (details.Count == 0 && effects.Formations > 0)
            details.Add(Loc.F("부대에 효과를 준 횟수 {0}회", effects.Formations));
        return details.Count == 0 ? result : result + "\n" + string.Join(", ", details);
    }

    private void OpenPostbattleOrders()
    {
        if (CampaignOverlayOpen || _run is not { AwaitingBattle: null } run
            || (uint)_battleReviewIndex >= (uint)_shownBattleReviews.Length)
        {
            return;
        }

        SavedBattleReview review = _shownBattleReviews[_battleReviewIndex];
        if (!CanReviewPostbattleOrders(run, review) && !review.HasRecentTechniqueUse(run.World.Tick))
            return;

        OpenSupplyLine(review);
        if (_supplyLineCard is { IsOpen: true })
            HideBattleReviewNotice();
    }

    private void BuildBattleReviewNotice()
    {
        Panel notice = Widgets.Panel("panel_glass", Vector2.Zero, new Vector2(1, BattleReviewHeight));
        notice.Name = "CampaignBattleReviews";
        _battleReviewNotice = notice;
        _hudView!.AddChild(notice);
        _battleReviewLabel = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(6, 1), new Vector2(1, 20), UiPalette.GoldHi);
        _battleReviewLabel.Name = "CampaignBattleReviewNotice";
        _battleReviewLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _battleReviewLabel.VerticalAlignment = VerticalAlignment.Center;
        _battleReviewLabel.ClipText = true;
        _battleReviewLabel.MouseFilter = Control.MouseFilterEnum.Pass;
        notice.AddChild(_battleReviewLabel);
        _battleReviewPage = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, new Vector2(31f, 17f),
            UiPalette.Cream, HorizontalAlignment.Center);
        _battleReviewPage.Name = "BattleReviewPage";
        _battleReviewPage.VerticalAlignment = VerticalAlignment.Center;
        notice.AddChild(_battleReviewPage);
        _battleReviewPrevious = AddButton("PreviousBattleReview", "‹", Loc.T("이전 전투 보고"), () => MoveBattleReview(-1));
        _battleReviewNext = AddButton("NextBattleReview", "›", Loc.T("다음 전투 보고"), () => MoveBattleReview(1));
        _battleReviewClose = AddButton("CloseBattleReviews", "×", Loc.T("닫기"), HideBattleReviewNotice);

        _battleReviewOrders = AddButton("BattleFollowUpOrders", Loc.T("전투 뒤 명령"),
            Loc.T("전투 뒤 가능한 명령 보기"), OpenPostbattleOrders);

        Button AddButton(string name, string symbol, string tooltip, Action action)
        {
            Button button = HotkeyButtons.Make(symbol);
            button.Alignment = HorizontalAlignment.Center;
            button.Name = name;
            button.TooltipText = tooltip;
            button.Pressed += action;
            notice.AddChild(button);
            button.Size = new Vector2(BattleReviewButtonWidth, 17f);
            return button;
        }
    }

    private void HideBattleReviewNotice()
    {
        if (_battleReviewNotice is not { Visible: true } notice)
            return;

        _battleReviewFade?.Kill();
        notice.Hide();
    }

    private static string BattleWoundText(SavedBattleReview review) => review.Wounds is { } wounds
        ? Loc.F("돌아온 중상병 {0}명, 사기 −{1}, 피로 +{2}", wounds.Wounded, wounds.MoraleLoss, wounds.FatigueGain)
        : string.Empty;

    private static string BattleReviewSummary(CampaignRun run, SavedBattleReview review)
    {
        string result = review.WinningArmy < 0 ? Loc.T("무승부")
            : review.WinningArmy == review.Army ? Loc.T("승리") : Loc.T("패배");
        return Loc.F("{0} 전투 {1}, 병력 {2} → {3}", run.RegionName(review.Region), result, review.Deployed, review.Remaining);
    }

    private static string BattleReviewText(CampaignRun run, SavedBattleReview review)
    {
        string summary = BattleReviewSummary(run, review);
        if (review.CommanderStatus == BattleReviewCommanderStatus.Killed)
            return $"{summary}, {Loc.F("{0} 사망", run.PersonName(review.Commander))}";
        if (review.CommanderStatus == BattleReviewCommanderStatus.Captured)
            return $"{summary}, {Loc.F("{0} 포로", run.PersonName(review.Commander))}";
        if (review.CommanderStatus == BattleReviewCommanderStatus.Escaped && review.EscapeRegion >= 0)
        {
            return $"{summary}, {Loc.F("{0} 생환, {1}에 도착", run.PersonName(review.Commander),
                run.RegionName(review.EscapeRegion))}";
        }

        if (review.WinningArmy != review.Army && review.RetreatTo >= 0
            && run.World.ArmyById(review.Army) is { IsAlive: true } army)
        {
            string refuge = run.RegionName(review.RetreatTo);
            string retreat = army.Node == review.RetreatTo ? Loc.F("{0}에 도착", refuge) : Loc.F("{0} 쪽으로 후퇴", refuge);
            return $"{summary}, {retreat}";
        }

        return summary;
    }

    private void FocusPlayerBattleReview(CampaignRun run, SavedBattleReview review)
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
