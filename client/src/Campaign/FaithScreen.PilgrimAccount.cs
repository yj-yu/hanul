using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FaithScreen
{
    private Button? _pilgrimAccountButton;
    private PilgrimAccountOffer? _pilgrimAccountOffer;
    private bool _pilgrimAccountEnglish;
    private CampaignWorld? _pilgrimAccountWorld;
    private Label? _pilgrimAccountReceipt;
    private int _pilgrimAccountHeard = -1;

    private void BuildPilgrimAccountButton()
    {
        _pilgrimAccountButton = HotkeyButtons.Make(string.Empty, keyCaption: "L");
        _pilgrimAccountButton.Position = new Vector2(W - 220, Bottom + 4);
        _pilgrimAccountButton.Size = new Vector2(208, 21);
        _pilgrimAccountButton.ClipText = true;
        _pilgrimAccountButton.Hide();
        _pilgrimAccountButton.Pressed += () =>
        {
            if (AcceptPilgrimAccount())
            {
                Refresh();
            }
        };
        AddChild(_pilgrimAccountButton);
        _pilgrimAccountReceipt = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(W - 220, Bottom + 8),
            new Vector2(208, 14), UiPalette.GoldHi, HorizontalAlignment.Right);
        _pilgrimAccountReceipt.ClipText = true;
        _pilgrimAccountReceipt.Hide();
        AddChild(_pilgrimAccountReceipt);
    }

    private void ShowPilgrimAccount(CampaignWorld world, Character? hero)
    {
        PilgrimAccountOffer? offer = hero is not null ? world.PilgrimAccountOf(hero) : null;
        int heard = -1;
        if (hero is not null && world.IsBusy(hero) && world.SoulOf(hero.Id) is { } soul
            && soul.Memories.Count > 0 && soul.Memories[^1] is { Kind: MemoryKind.PilgrimAccountHeard } memory
            && memory.Region == world.LocationOf(hero) && memory.Day == world.Day)
        {
            heard = memory.Other;
        }

        if (_pilgrimAccountWorld == world && _pilgrimAccountOffer == offer
            && _pilgrimAccountEnglish == Loc.IsEnglish && _pilgrimAccountHeard == heard)
        {
            return;
        }

        _pilgrimAccountWorld = world;
        _pilgrimAccountOffer = offer;
        _pilgrimAccountEnglish = Loc.IsEnglish;
        _pilgrimAccountHeard = heard;
        _pilgrimAccountButton!.Visible = offer.HasValue;
        _pilgrimAccountReceipt!.Visible = heard >= 0;
        _detail!.Size = new Vector2(offer.HasValue || heard >= 0 ? W - 240 : W - 24, 30);
        if (heard >= 0)
        {
            _pilgrimAccountReceipt.Text = Loc.F("이야기를 들었다 · 신앙 수련 +{0}", CampaignWorld.PilgrimAccountPractice);
        }
        if (offer is { } account)
        {
            string witness = _run!.PersonName(account.Witness);
            string site = _run.RegionName(account.Region);
            _pilgrimAccountButton.Text = Loc.F("{0}의 이야기 · {1}시간", witness, CampaignWorld.PilgrimAccountHours);
            _pilgrimAccountButton.TooltipText = Loc.F("여비를 도운 {0}에게 성지 {1}에서 직접 듣는다. 신앙 수련 +{2} · {3}",
                witness, site, CampaignWorld.PilgrimAccountPractice, world.LoreDefs[account.Lore].Names.Local());
        }
    }

    private bool AcceptPilgrimAccount()
    {
        if (!Visible || _page != Page.Mine || _pilgrimAccountOffer is not { } offer || _run?.Hero is not { } hero
            || _run.World.PilgrimAccountOf(hero) != offer)
        {
            return false;
        }

        _run.HearPilgrimAccount(offer);
        if (!_run.Time.Running)
        {
            _run.StepOnce();
        }

        return true;
    }
}
