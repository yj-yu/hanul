using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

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

    private Panel? _witnessLetter;
    private bool _resumeKitchen;

    // Keep the signatory's response beside the casualty report while the map is paused.
    private void PresentWitnessLetter(CampaignRun run, IReadOnlyList<CampaignEvent> fresh)
    {
        if (_witnessLetter is not null && (run.Time.Running || run.AwaitingBattle is not null))
        {
            _witnessLetter.QueueFree();
            _witnessLetter = null;
            _resumeKitchen = false;
        }
        if (_resumeKitchen && !CampaignOverlayOpen)
        {
            _resumeKitchen = false;
            _witnessLetter?.Show();
        }

        PresentKitchenVisit(run, fresh);
        PresentPassOrder(run);
        PresentPassExile(run);
        PresentHearth(run);
        CampaignEvent? pledge = fresh.LastOrDefault(e => e.Kind is CampaignEventKind.BattlePledgeKept or CampaignEventKind.BattlePledgeBroken);
        if (pledge is null && (_witnessLetter is not null || run.Time.Running || !run.HeroMode
            || run.AwaitingBattle is not null || CampaignOverlayOpen))
            return;

        // When a save is opened the live event has gone, but the unanswered offer is still in the world.
        FieldKitchenOffer? kitchen = run.HeroMode ? run.World.FieldKitchenFor(run.HeroId) : null;
        if (pledge is null && kitchen is null)
            return;
        int commander = pledge?.CharacterA ?? run.HeroId;
        int signer = pledge?.CharacterB ?? kitchen!.Value.Witness;
        int region = pledge?.Region ?? kitchen!.Value.Region;
        if (kitchen is { } pending && (pending.Commander != commander || pending.Witness != signer || pending.Region != region))
            kitchen = null;
        string verdict = pledge is null ? Loc.F("{0} 전투 뒤 아직 군량을 나누지 않았습니다.", run.RegionName(region))
            : run.PledgeVerdict(pledge);
        if (_hudView is null || run.AwaitingBattle is not null || run.World.CharacterById(signer) is not { } witness
            || SoulText.PledgeGreeting(run, witness.Id, commander) is not { } words)
        {
            _menu?.Toast(verdict);
            return;
        }

        _witnessLetter?.QueueFree();
        bool kept = pledge is null ? run.World.RememberedPledge(signer, commander)?.Kind == MemoryKind.WitnessedBattlePledgeKept
            : pledge.Kind == CampaignEventKind.BattlePledgeKept;
        Color trim = kept ? UiPalette.Jade : UiPalette.Vermilion.Lightened(0.28f);
        PassCommand? watch = kitchen is { } meal && run.World.PassCommandAgainst(commander) is { Order: PassOrder.Deciding } enemy
            && enemy.Battle == meal.Battle && enemy.Loser == meal.Army && enemy.Region == meal.Region ? enemy : null;
        const int width = 420;
        int height = watch.HasValue ? 213 : kitchen.HasValue ? 175 : 87;
        var letter = Widgets.Panel("panel_title", new Vector2(MapFrame.GetCenter().X - width / 2f, MapFrame.End.Y - height - 5),
            new Vector2(width, height));
        _resumeKitchen = false;
        _witnessLetter = letter;
        letter.Name = "WitnessLetter";
        letter.MouseFilter = Control.MouseFilterEnum.Stop;
        _hudView.AddChild(letter);

        var portrait = FaceArt.ForHud(PortraitArt.ForCharacter(run.World, witness, run.HeroId, 48));
        letter.AddChild(Widgets.Portrait(portrait, 48, trim, new Vector2(10, 9), maxHeight: 48));
        letter.AddChild(Widgets.Text(Loc.F("증인 {0}의 전갈", run.PersonName(witness.Id)), TextStyle.Heading,
            new Vector2(73, 7), new Vector2(312, 15), UiPalette.GoldHi));
        Label quote = Widgets.Text($"“{words}”", TextStyle.Small, new Vector2(73, 26), new Vector2(336, 28), UiPalette.Cream);
        quote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        quote.ClipText = true;
        quote.TooltipText = quote.Text;
        quote.MouseFilter = Control.MouseFilterEnum.Pass;
        letter.AddChild(quote);
        Label outcome = Widgets.Text(verdict, TextStyle.Small, new Vector2(73, 55), new Vector2(337, 13), trim);
        outcome.ClipText = true;
        letter.AddChild(outcome);
        string consequence = kept ? Loc.T("이후 60일간 군령 신뢰 +2")
            : Loc.T("군령 신뢰 -4. 생환 약속을 지키거나 60일이 지나야 이 증인이 승전에 서명합니다.");
        if (kept && run.HeroId == commander && run.World.PledgeSurveyor(commander, region) is not null)
            consequence = Loc.T("군령 신뢰 +2. 이 고을에서 다시 싸우면 증인이 귀환병의 야전 약도를 전합니다.");
        letter.AddChild(Widgets.Text(consequence, TextStyle.Small, new Vector2(73, 69), new Vector2(337, 13), UiPalette.CreamLo));
        Button people = Widgets.Button(Loc.T("인물 관계"), new Vector2(7, 64), new Vector2(60, 17), small: true, padding: 1);
        people.Name = "WitnessRelations";
        people.Pressed += () =>
        {
            if (_run == run && !CampaignOverlayOpen && _peoplePanel?.OpenRelations(run, witness.Id) == true)
            {
                _resumeKitchen = (kitchen.HasValue && run.World.FieldKitchenFor(run.HeroId) is not null)
                    || (watch is { } scout && run.World.PassCommandAgainst(run.HeroId) is { Order: PassOrder.Deciding } live
                        && live.Battle == scout.Battle);
                letter.Hide();
            }
        };
        letter.AddChild(people);
        if (kitchen is { } offer)
            AddFieldKitchen(run, letter, quote, offer, watch);
        letter.AddChild(PanelChrome.CloseButton(width, "Esc", letter.Hide));
        UiFx.PopIn(letter);
    }

    private void AddFieldKitchen(CampaignRun run, Panel letter, Label quote, FieldKitchenOffer offer, PassCommand? watch)
    {
        letter.AddChild(new ColorRect
        {
            Color = UiPalette.Line, Position = new Vector2(11, 87), Size = new Vector2(398, 1),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        string region = run.RegionName(offer.Region);
        KitchenAdvice advice = run.World.KitchenAdvice(offer);
        Label title = Widgets.Text(Loc.F("귀환길의 한 끼    군량 {0}일 중 하루치", offer.FoodDays), TextStyle.Heading,
            new Vector2(12, 92), new Vector2(395, 15), UiPalette.GoldHi);
        letter.AddChild(title);
        Label market = Widgets.Text(Loc.F("장터 식량 {0}% → {1}%", advice.Coverage, advice.AfterCoverage), TextStyle.Small,
            new Vector2(295, 94), new Vector2(112, 14), UiPalette.Jade);
        market.ClipText = true;
        market.Visible = offer.CanShare;
        letter.AddChild(market);
        string tend = Loc.F("중상병 {0}명 돌보기", offer.Wounded);
        string share = Loc.F("마을에 {0}인분 나누기", offer.Portions);
        string explanation = offer.CanTend
            ? Loc.F("죽을 끓이면 사기 +{0}, 피로 −{1}. 주민 몫은 {2} 장터에 보탭니다.", offer.Morale, offer.Fatigue, region)
            : Loc.F("치료 부담이 없습니다. {0} 장터에 곡식을 보탤 수 있습니다.", region);
        if (!offer.CanShare)
            explanation = Loc.F("근처에 장터가 없습니다. 죽을 끓이면 사기 +{0}, 피로 −{1}.", offer.Morale, offer.Fatigue);
        if (offer.Wounded == 0 && run.World.KitchenVisitFor(offer.Commander) is { Stage: KitchenVisitStage.Waiting } back
            && back.From == back.To && back.Army == offer.Army)
        {
            tend = Loc.T("새 중상자 없음");
            explanation = Loc.F("새 중상자는 없습니다. 앞서 다친 {0}명은 {1} 관아에서 돌볼 예정입니다.",
                back.Wounded, run.RegionName(back.To));
        }
        Label note = Widgets.Text(explanation, TextStyle.Small, new Vector2(12, 109), new Vector2(396, 15), UiPalette.Cream);
        letter.AddChild(note);

        string request = advice.Preferred switch
        {
            FieldKitchenChoice.Tend => Loc.T("“다친 사람들부터 한 술 먹여 주세요.”"),
            FieldKitchenChoice.Share when advice.Relative >= 0 => Loc.F("“제 가족 {0}도 이 고을에 남았어요. 그 집에도 한 그릇 부탁드려요.”",
                run.PersonName(advice.Relative)),
            FieldKitchenChoice.Share => Loc.T("“마을에 곡식이 모자랍니다. 떠난 이들이 돌아오려면 밥부터 있어야죠.”"),
            _ when offer.FoodDays <= 2 => Loc.T("“다음 끼니도 빠듯해요. 행군을 위해 남겨 두세요.”"),
            _ => Loc.T("“그 군량은 돌아가는 길에 쓰세요.”"),
        };
        Label appeal = Widgets.Text(request, TextStyle.Small, new Vector2(12, 125), new Vector2(396, 15), UiPalette.GoldHi);
        letter.AddChild(appeal);
        var row = new Control { Position = new Vector2(10, 144), Size = new Vector2(400, 22) };
        letter.AddChild(row);
        Action? afterMeal = watch is { } scout ? AddPassLookout(run, letter, scout, offer.CanShare) : null;
        AddOption(FieldKitchenChoice.Tend, tend, 0, 132, offer.CanTend);
        AddOption(FieldKitchenChoice.Share, share, 136, 145, offer.CanShare);
        AddOption(FieldKitchenChoice.Keep, Loc.T("행군에 남기기"), 285, 115, true);

        void AddOption(FieldKitchenChoice choice, string caption, int x, int width, bool enabled)
        {
            Button button = Widgets.Button(caption, new Vector2(x, 0), new Vector2(width, 22), small: true, padding: 2);
            button.Name = $"Kitchen{choice}";
            button.Disabled = !enabled;
            row.AddChild(button);
            button.Pressed += () =>
            {
                if (_run != run || CampaignOverlayOpen || !row.Visible)
                    return;
                if (!run.ServeKitchen(offer, choice))
                {
                    letter.QueueFree();
                    _witnessLetter = null;
                    _menu?.Toast(Loc.T("부대 사정이 달라져 군량을 나누지 못했습니다."));
                    return;
                }

                row.Hide();
                market.Visible = choice == FieldKitchenChoice.Share;
                market.Position = new Vector2(295, 148);
                appeal.Text = choice switch
                {
                    FieldKitchenChoice.Share when advice.Relative >= 0 =>
                        Loc.F("{0}에게도 한 끼가 돌아갔습니다.", run.PersonName(advice.Relative)),
                    FieldKitchenChoice.Share when advice.Coverage == 100 =>
                        Loc.T("이미 식량이 충분해 나눠 준 곡식은 장터에 비축합니다."),
                    _ => "",
                };
                title.Text = choice switch
                {
                    FieldKitchenChoice.Tend => Loc.F("중상병 {0}명에게 따뜻한 죽을 건넸습니다.", offer.Wounded),
                    FieldKitchenChoice.Share => Loc.F("{0} 장터에 군량 {1}인분을 보탰습니다.", region, offer.Portions),
                    _ => Loc.T("다음 행군을 위해 군량을 남겼습니다."),
                };
                note.Text = choice == FieldKitchenChoice.Tend ? Loc.F("사기 +{0}    피로 −{1}", offer.Morale, offer.Fatigue)
                    : choice == FieldKitchenChoice.Share ? Loc.T("장터의 곡식은 주민의 식량과 귀향 여건에 반영됩니다.")
                    : Loc.T("병사와 주민에게 나눈 군량은 없습니다.");
                if (SoulText.PledgeGreeting(run, offer.Witness, offer.Commander) is { } reply)
                    quote.Text = quote.TooltipText = $"“{reply}”";
                int remaining = run.World.ArmyById(offer.Army)?.Food.FloorToInt() ?? 0;
                letter.AddChild(Widgets.Text(Loc.F("남은 군량 {0}일    Z 연대기", remaining), TextStyle.Overlay,
                    new Vector2(12, 148), new Vector2(396, 15), UiPalette.Jade));
                if (choice == FieldKitchenChoice.Share && run.World.KitchenVisitFor(offer.Commander) is { } visit
                    && run.World.OffersKitchenShelter(visit))
                {
                    market.Position = new Vector2(295, 94);
                    note.Text = Loc.F("“{0} 관아를 열어 두겠습니다. 회군하시면 한 시간 곁을 지키지요.”", region);
                    appeal.Text = Loc.F("회군하면 {0} 방면의 행군을 멈춥니다.", run.RegionName(visit.To));
                    AddMarchOrder(visit, true);
                    AddMarchOrder(visit, false);
                }
                afterMeal?.Invoke();
                GameAudio.Play("confirmation_001", -8f, 300);
            };
        }

        void AddMarchOrder(KitchenVisit visit, bool turnBack)
        {
            Button order = Widgets.Button(turnBack ? Loc.F("회군  {0}", region) : Loc.T("행군 계속"),
                new Vector2(turnBack ? 161 : 288, 144), new Vector2(122, 22), small: true, padding: 2);
            order.Name = turnBack ? "ReturnToHall" : "ContinueMarch";
            order.Pressed += () =>
            {
                if (_run != run || CampaignOverlayOpen || run.Time.Running || !letter.Visible
                    || !run.World.OffersKitchenShelter(visit))
                    return;
                if (turnBack)
                    run.ReturnToHall(visit);
                else
                    run.Time.Resume();
                letter.Hide();
            };
            letter.AddChild(order);
        }
    }

    // The enemy has seen the column withdraw. Show what the scouts can observe, never the outcome in advance.
    private Action AddPassLookout(CampaignRun run, Panel letter, PassCommand scout, bool canShare)
    {
        Color ink = UiPalette.Vermilion.Lightened(0.32f);
        letter.AddChild(new ColorRect
        {
            Color = UiPalette.Line, Position = new Vector2(11, 170), Size = new Vector2(398, 1),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        var portrait = FaceArt.ForHud(PortraitArt.ForCharacter(run.World, run.World.CharacterById(scout.General), run.HeroId, 24));
        letter.AddChild(Widgets.Portrait(portrait, 24, ink, new Vector2(10, 175), maxHeight: 24, animate: false));
        string name = PeopleText.Subject(run.PersonName(scout.General));
        var heading = Widgets.Text(Loc.F("적장 {0} 지켜보고 있습니다.", name), TextStyle.Heading,
            new Vector2(46, 175), new Vector2(256, 15), ink);
        heading.ClipText = true;
        heading.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        heading.TooltipText = heading.Text;
        heading.MouseFilter = Control.MouseFilterEnum.Pass;
        letter.AddChild(heading);
        string hint = canShare
            ? Loc.T("마을에 군량을 나누면 성문에 머물 수도 있습니다. 그냥 떠나면 추격할지 모릅니다.")
            : Loc.T("적군이 회군하는 병사들을 뒤쫓을 수 있습니다.");
        var line = Widgets.Text(hint, TextStyle.Small, new Vector2(46, 191), new Vector2(362, 14), UiPalette.Cream);
        letter.AddChild(line);

        return () =>
        {
            if (run.World.PassCommandAgainst(run.HeroId) is not { Order: PassOrder.Deciding } live || live.Battle != scout.Battle)
            {
                heading.Hide();
                line.Text = Loc.T("적장의 움직임을 더는 살필 수 없습니다.");
                return;
            }
            line.Text = Loc.T("시간을 조금 흘려 적장이 어디로 향하는지 살펴봅니다.");
            line.Size = new Vector2(256, 14);
            Button wait = Widgets.Button(Loc.T("적장 살피기"), new Vector2(307, 179), new Vector2(102, 22), small: true, padding: 2);
            wait.Name = "WaitForPassOrder";
            wait.Pressed += () =>
            {
                if (_run != run || CampaignOverlayOpen || run.Time.Running || !letter.Visible
                    || run.World.PassCommandAgainst(run.HeroId) != live)
                    return;
                run.WaitForPassOrder(live);
                letter.Hide();
            };
            letter.AddChild(wait);
        };
    }

    private void PresentPlayerBattleReview(CampaignRun run)
    {
        if (run.AwaitingBattle is not null || run.AutoResolvingBattle is not null)
        {
            // Selecting a pledge gives the witness and kitchen priority on return.
            if (run.AwaitingBattle is { } battle)
            {
                if (run.PledgeFor(battle) != null) run.FieldBattleId = null;
                else if (run.FieldBattleId != battle.Id && WalkingField && _fieldView is { Peek: false }
                    && run.Hero is { IsAlive: true, Army: >= 0 } hero
                    && (hero.Army == battle.ArmyA || hero.Army == battle.ArmyB)
                    && World.ArmyById(hero.Army) is { AtSea: false } army && army.General == hero.Id
                    && CampaignBattles.AssaultOf(World, battle) == null)
                    run.FieldBattleId = battle.Id;
            }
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
        int? fieldBattle = run.FieldBattleId;
        run.FieldBattleId = null;
        if (reports.Length == 1 && fieldBattle == reports[0].BattleId)
        {
            ReturnToFieldArmy(run, reports[0]);
            // The gate already shows who was captured. Keep its roads and
            // dialogue clear on release. Next Up can still open this review.
            if (WalkingField && run.HeroInCustody && reports[0].Commander == run.HeroId
                && reports[0].CommanderStatus == BattleReviewCommanderStatus.Captured)
                return;
        }
        ShowBattleReview(run, 0, automatic: true);
    }

    private void ReturnToFieldArmy(CampaignRun run, SavedBattleReview report)
    {
        // Auto-resolve keeps the current view. Only a new scene needs to read
        // the survivors' live leg (which may now point back down the road).
        if (ExploringLocally || _fieldView == null
            || run.Hero is not { IsAlive: true } hero || report.Commander != hero.Id
            || World.FieldKitchenFor(hero.Id) != null) return;

        // Captivity dissolves the file. Return to the actual place of capture
        // even if the encounter overlay has not closed on the first frame.
        // It keeps input priority until dismissed (FieldView.WorldInputBlocked).
        if (report.CommanderStatus == BattleReviewCommanderStatus.Captured && run.HeroInCustody
            && hero.Region == report.Region && World.HasTown(hero.Region))
        {
            _fieldView.Enter(run, _sprites);
            return;
        }

        if (CampaignOverlayOpen || report.CommanderStatus != BattleReviewCommanderStatus.None || report.Remaining <= 0
            || report.Army != hero.Army
            || World.ArmyById(report.Army) is not { IsAlive: true, AtSea: false } army
            || army.General != hero.Id || !run.Commands(army))
            return;

        if (ArmyRoad.Current(run) != null
            || army is { State: ArmyState.Idle, Node: >= 0 } && !World.IsSea(army.Node))
            _fieldView.Enter(run, _sprites);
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
        label.TooltipText = JoinHint(text, CompanyReview(run, review), BattleWoundText(review), TechniqueReviewText(review));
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
                int points = run.World.DojoPracticeOf(hero, hall)!.Value.Points;
                var preview = new TechniquePracticePreview(option.Training.Practice, option.Training.NextPractice, points, points);
                string caption = Loc.F("{0}, {1}", run.RegionName(school.Region), hall.Names.Local());
                string hint = JoinHint(DojoScreen.SchoolJourneyTerms(hero, school), GeneralSkillText.PracticeResult(option.Training, preview));
                var choice = new DoorChoice(caption, null, () => OpenBattleSchoolRoad(run, card, review, skill, school), hint);
                roads.Add((true, school.SilverShortfall(hero.Silver) == 0, school.CompletionTicks, school.Region, choice));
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
        if (_peoplePanel?.OpenRoadDestination(run, shown.Town, reason: reason, trainingActivity: shown.Activity.Id,
                trainingTechnique: option.Training.Signature.Id) == true)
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
        if (_peoplePanel?.OpenRoadDestination(run, shown.Region, reason: reason, school: hall.Id,
                trainingTechnique: option.Training.Signature.Id) == true)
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
        if (effects.ChargeHitsWeakened > 0)
            details.Add(Loc.F("돌격 {0}회 약화, 피해 {1} 감소", effects.ChargeHitsWeakened, effects.ChargeDamagePrevented));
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

    private static string CompanyReview(CampaignRun run, SavedBattleReview review)
    {
        return string.Join("\n", review.Company.Select(entry =>
        {
            string fate = entry.Fate switch
            {
                CompanionFate.Fallen => Loc.IsEnglish ? "Fell in battle" : "전사",
                CompanionFate.Captured => Loc.IsEnglish ? "Taken prisoner" : "포로",
                _ => Loc.IsEnglish ? "Survived" : "생존",
            };
            return $"{run.PersonName(entry.Person)} · {fate}";
        }));
    }

    private static string BattleReviewText(CampaignRun run, SavedBattleReview review)
    {
        string summary = BattleReviewSummary(run, review);
        var losses = review.Company.Where(c => c.Fate != CompanionFate.Survived).ToArray();
        if (losses.Length > 0)
        {
            string name = run.PersonName(losses[0].Person);
            string fate = losses[0].Fate == CompanionFate.Fallen
                ? Loc.IsEnglish ? "fell" : "전사"
                : Loc.IsEnglish ? "captured" : "포로";
            summary += $" · {name} {fate}";
            if (losses.Length > 1) summary += $" +{losses.Length - 1}";
        }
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
