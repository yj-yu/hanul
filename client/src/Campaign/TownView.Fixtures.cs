using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The room's things do something: sit at a tavern table and drink, warm up by the hearth and sing, work the
/// bellows at the forge or strike at the anvil, browse the shelves and jars of the market, pray at the altar, study at
/// a desk, spar with the yard's dummies. Each fixture names the town activities it leads to (the first the hero can
/// do wins), so walking up to a thing and pressing E is the same as picking the deed from the list.
/// </summary>
public partial class TownView
{
    private static readonly Dictionary<string, string[]> FixtureDeeds = new(StringComparer.Ordinal)
    {
        ["f_table"] = new[] { "drink", "buy_round", "caravan_tales", "arm_wrestle" },
        ["f_hearth"] = new[] { "tavern_song", "caravan_tales" },
        ["f_forge"] = new[] { "bellows", "guild_apprentice" },
        ["f_anvil"] = new[] { "forge_blade", "forge_commission", "bellows" },
        ["f_rack"] = new[] { "drill_arms", "appraise" },
        ["f_dummy"] = new[] { "drill_arms", "master_drill", "train_students" },
        ["f_altar"] = new[] { "pray", "donate", "penance_offering" },
        ["f_idol"] = new[] { "shrine_night_vigil", "lotus_meditation", "pray" },
        ["f_desk"] = new[] { "study", "copy_scrolls", "write_poem", "clerk_work" },
        ["f_scrolls"] = new[] { "herb_lore", "study", "copy_scrolls" },
        ["f_shelf"] = new[] { "haggle_jade", "appraise", "drink" },
        ["f_jars"] = new[] { "spice_trade", "drink" },
        ["f_crates"] = new[] { "wholesale", "haul_sacks", "dock_work" },
        ["f_maptable"] = new[] { "sea_trade", "seek_audience", "petition_for_town", "study_formations" },
        ["f_dice"] = new[] { "dice_den", "run_table" },
        ["f_bed"] = new[] { "guard_duty", "night_watch_volunteer" },
    };

    private const string HarbourChartPiece = "f_haein_chart";
    private Dictionary<string, ActivityDef>? _deeds;
    private int _fixture = -1;
    private ActivityDef? _fixtureDeed;
    private string? _fixtureWhy;
    private readonly List<(Vector2 At, string Text, Color Colour, float Life)> _fixtureFx = new();

    private static string FixtureDeedKey(string piece) => piece == "f_hanmoe_training_rack" ? "f_rack" : piece;

    /// <summary>The nearest fixture within reach that leads somewhere, and the deed it would start.</summary>
    private void FindFixture()
    {
        _fixture = -1;
        _fixtureDeed = null;
        _fixtureWhy = null;
        if (_run is null || InsideHome || NearKeeper || _run.Hero is not { } hero)
        {
            return;
        }

        float best = 24f;
        for (int i = 0; i < _furniture.Count; i++)
        {
            float d = _hero.DistanceTo(_furniture[i].Feet);
            string piece = _furniture[i].Piece;
            // Keep the guest's last steps available for Follow. The key
            // used to rise should not suddenly buy a drink on this stool.
            if (piece == "f_table" && _furniture[i].Feet == InnGuestAisle.Tool
                && (LunchTableInUse || _hero == LunchSeat)) continue;
            if (d < best && (piece == HarbourChartPiece || FixtureDeeds.ContainsKey(FixtureDeedKey(piece))))
            {
                best = d;
                _fixture = i;
            }
        }

        if (_fixture < 0)
        {
            return;
        }

        if (_furniture[_fixture].Piece == HarbourChartPiece)
        {
            return;
        }

        CampaignWorld world = _run.World;
        string venue = _inside?.Venue ?? "tavern";
        foreach (string name in FixtureDeeds[FixtureDeedKey(_furniture[_fixture].Piece)])
        {
            if (!Deeds(world).TryGetValue(name, out ActivityDef? def) || def.Venue != venue)
            {
                continue;
            }

            string? why = world.ActivityObstacle(hero, def);
            if (why is null)
            {
                _fixtureDeed = def;
                _fixtureWhy = null;
                return;
            }

            if (_fixtureDeed is null)
            {
                _fixtureDeed = def;
                _fixtureWhy = why;
            }
        }

        if (_fixtureDeed is null)
        {
            _fixture = -1;
        }
    }

    private Dictionary<string, ActivityDef> Deeds(CampaignWorld world)
    {
        if (_deeds is null)
        {
            _deeds = new Dictionary<string, ActivityDef>(StringComparer.Ordinal);
            foreach (ActivityDef def in world.ActivityList)
            {
                _deeds[def.Id.Name] = def;
            }
        }

        return _deeds;
    }

    private string FixturePrompt()
    {
        if (_furniture[_fixture].Piece == HarbourChartPiece)
        {
            return Loc.T("E 해도를 본다");
        }

        return _fixtureWhy is null
            ? Loc.F("E {0}, {1}시간", _fixtureDeed!.Names.Local(), _fixtureDeed.Hours)
            : Loc.F("{0}, {1}", _fixtureDeed!.Names.Local(), LifeText.Obstacle(_fixtureWhy));
    }

    /// <summary>Does the fixture's deed (E beside it).</summary>
    private bool UseFixture()
    {
        if (_fixture < 0 || _run is null)
        {
            return false;
        }

        if (_furniture[_fixture].Piece == HarbourChartPiece)
        {
            VenueEntered?.Invoke("harbour");
            return true;
        }

        if (_fixtureDeed is not { } deed)
        {
            return false;
        }

        Vector2 at = _furniture[_fixture].Feet - new Vector2(0, 24);
        if (_fixtureWhy is { } why)
        {
            _fixtureFx.Add((at, LifeText.Obstacle(why), new Color("#ff8a7a"), 2f));
            GameAudio.Play("error_001", -10f, 100);
            return true;
        }

        _run.DoActivity(deed.Id);
        if (!_run.Time.Running)
        {
            _run.StepOnce();
        }

        _fixtureFx.Add((at, Loc.F("{0}, {1}시간", deed.Names.Local(), deed.Hours), UiPalette.GoldHi, 2.4f));
        GameAudio.Play(deed.Cost > 0 ? "handleCoins1" : "confirmation_001", -9f, 100);
        return true;
    }

    /// <summary>The fixture in reach glows; deeds done float up from it.</summary>
    private void PaintFixtures(Node2D canvas, float delta)
    {
        if (_fixture >= 0 && _fixture < _furniture.Count)
        {
            Vector2 feet = _furniture[_fixture].Feet;
            float pulse = 0.5f + 0.3f * Mathf.Sin(_time * 5f);
            canvas.DrawArc(feet - new Vector2(0, 4), 12f, 0, Mathf.Tau, 20, new Color(_fixtureWhy is null ? UiPalette.GoldHi : new Color("#ff8a7a"), pulse), 1f);
        }

        for (int i = _fixtureFx.Count - 1; i >= 0; i--)
        {
            (Vector2 at, string text, Color colour, float life) = _fixtureFx[i];
            life -= delta;
            if (life <= 0)
            {
                _fixtureFx.RemoveAt(i);
                continue;
            }

            _fixtureFx[i] = (at - new Vector2(0, delta * 10f), text, colour, life);
            float alpha = Mathf.Clamp(life, 0f, 1f);
            Vector2 left = at - new Vector2(text.Length * 2.5f, 0);
            canvas.DrawString(PixelFont.Small, left + Vector2.One, text, HorizontalAlignment.Left, -1, PixelFont.SmallSize, new Color(0, 0, 0, 0.7f * alpha));
            canvas.DrawString(PixelFont.Small, left, text, HorizontalAlignment.Left, -1, PixelFont.SmallSize, new Color(colour, alpha));
            for (int k = 0; k < 3; k++)
            {
                float t = (life * 2f + k * 0.33f) % 1f;
                canvas.DrawRect(new Rect2(at + new Vector2(-8 + k * 8, 14 - t * 12f), new Vector2(1, 1)), new Color(colour, alpha * (1f - t)));
            }
        }
    }
}
