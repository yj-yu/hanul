using System.Globalization;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Faces;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Client.Campaign;

/// <summary>
/// The hero's-road setup: make a person (name, culture, sex, age, the five abilities from a point budget, two traits,
/// the town they set out from) or take one who already lives in the world of this scenario and seed. Everything is
/// available from the keyboard as well: ↑↓ pick a row, ←→ change it, Tab turns to the world's people, Enter sets
/// out. The choice goes to the campaign through <see cref="CampaignHandoff"/>.
/// </summary>
public partial class HeroSetupScene : Node2D
{
    public const string ScenePath = "res://scenes/HeroSetup.tscn";
    private const int Width = 640;
    private const int Height = 360;
    private const int RowHeight = 20;
    private const int PickRows = 15;
    private static readonly int TraitCount = Enum.GetValues<CharacterTrait>().Length;

    private enum Row
    {
        Given,
        Family,
        Culture,
        Sex,
        Age,
        Look,
        Shape,
        Valour,
        Wisdom,
        Command,
        Governance,
        Charm,
        TraitA,
        TraitB,
        Origin,
    }

    private ContentDatabase? _content;
    private CampaignSetup? _setup;
    private CampaignWorld? _preview;
    private CampaignMapArt.PreparedMap? _preparedMap;
    private System.Threading.Tasks.Task<CampaignWorld>? _previewTask;
    private string _scenario = CampaignSetup.DefaultScenario.ToString();
    private ulong _seed;
    private int _tab;
    private Row _row = Row.Origin;
    private int _pick;
    private int _scroll;
    private readonly List<Culture> _cultures = new();
    private readonly List<Region> _origins = new();
    private readonly List<Character> _candidates = new();
    private readonly int[] _abilities = { 55, 45, 50, 40, 50 };
    private int _culture;
    private Sex _sex = Sex.Male;
    private int _age = 20;
    private CharacterTrait _traitA = CharacterTrait.Brave;
    private CharacterTrait _traitB = CharacterTrait.Ambitious;
    private int _origin;
    private readonly int[] _lookPick = new int[Looks.GeneCount];
    private int _lookGene = (int)LookGene.Hair;
    // The painted face picked from the culture's portrait bank and which of its colourings.
    private int _face;
    private int _tone;
    private Control? _strip;
    private string _given = string.Empty;
    private string _family = string.Empty;
    private DeterministicRandom _names = null!;
    private Label? _title;
    private Label? _hint;
    private Label? _notice;
    private Label? _budget;
    private Control? _portrait;
    private Panel? _highlight;
    private readonly List<Label> _rowLabels = new();
    private readonly List<ColorRect> _abilityFills = new();
    private readonly List<Label> _rowValues = new();
    private readonly List<List<Label>> _pickRows = new();
    private readonly List<Control> _pickHits = new();
    private static readonly float[] ColumnX = { 10, 106, 195, 252, 343 };
    private Control? _createPanel;
    private Panel? _pickPanel;
    private string? _screenshotPath;
    private int _frames;
    private double _noticeLeft;

    public override void _Ready()
    {
        GameAudio.Attach(this);
        _seed = (ulong)System.Random.Shared.NextInt64(1, long.MaxValue);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--scenario=", StringComparison.Ordinal))
            {
                _scenario = arg["--scenario=".Length..];
            }
            else if (arg.StartsWith("--seed=", StringComparison.Ordinal))
            {
                _seed = ulong.Parse(arg["--seed=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--setup-screenshot=", StringComparison.Ordinal))
            {
                _screenshotPath = arg["--setup-screenshot=".Length..];
            }
            else if (arg == "--setup-pick")
            {
                _tab = 1;
            }
        }

        if (CampaignHandoff.Scenario is { } handedScenario)
        {
            _scenario = handedScenario;
        }

        if (CampaignHandoff.Seed is { } handedSeed)
        {
            _seed = handedSeed;
        }

        _content = ContentPaths.Selection;
        NameRoman.Use(_content);
        // Replay character rolls without ever consuming the world's random stream.
        _names = new DeterministicRandom(~_seed);
        _setup = BuildSetup(_content, _scenario, _seed);
        // The world's people take a second or two to make on the big maps: start now, off the frame.
        CampaignSetup preview = _setup;
        if (_screenshotPath == null && System.Environment.ProcessorCount > 1
            && CampaignSetup.ScenarioId(_scenario) is { Namespace: "core" } scenario)
        {
            _preparedMap = new CampaignMapArt.PreparedMap(preview.Content, preview.Seed, scenario);
            TreeExiting += () => _preparedMap?.Dispose();
        }
        if (!Drafting) _previewTask = System.Threading.Tasks.Task.Run(() => CampaignWorld.Create(preview.WithOfficerTraining()));
        foreach (ContentId id in _setup.Regions.Where(r => r.Kind == RegionKind.Land).Select(r => r.Culture).Distinct().OrderBy(c => c.Value, StringComparer.Ordinal))
        {
            _cultures.Add(_content.GetCulture(id));
        }

        if (Drafting)
        {
            _tab = 0;
            _cultures.Clear();
            _cultures.Add(_content.GetCulture(_setup.Factions[CampaignHandoff.DraftCourt].Culture));
            CommanderDraft.Train(Ability.Command, _names).CopyTo(_abilities, 0);
            (_traitA, _traitB) = CommanderDraft.Temperament(Ability.Command, _names);
        }
        if (CampaignHandoff.HeroCulture is { } wanted)
        {
            int at = _cultures.FindIndex(c => c.Id == wanted);
            _culture = at < 0 ? 0 : at;
        }

        RollNames();
        RollLooks();
        RefreshOrigins();
        if (CampaignHandoff.HeroOrigin is { } home)
            _origin = Math.Max(0, _origins.FindIndex(r => r.Id == home));
        Build();
        Refresh();
        PostFx.Attach(this, vignette: 0.30f);
    }

    public override void _Process(double delta)
    {
        if (_preparedMap is { Pending: true } map && PreviewReady && !_settingOut && !Input.IsAnythingPressed())
            map.PrepareNext();

        if (_tab == 1 && _preview is null && PreviewReady)
        {
            Refresh();
        }

        if (_noticeLeft > 0 && (_noticeLeft -= delta) <= 0 && _notice is not null)
        {
            _notice.Text = string.Empty;
            _hint!.Visible = true;
        }

        if (_screenshotPath is not null && ++_frames > 8)
        {
            Error saved = GetViewport().GetTexture().GetImage().SavePng(_screenshotPath);
            GD.Print($"screenshot {_screenshotPath} {saved}");
            GetTree().Quit();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_settingOut || @event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        bool typing = _tab == 0 && _row is Row.Given or Row.Family;
        if (typing && key.Keycode == Key.Backspace)
        {
            string current = _row == Row.Given ? _given : _family;
            if (current.Length > 0)
            {
                current = current[..^1];
                if (_row == Row.Given)
                {
                    _given = current;
                }
                else
                {
                    _family = current;
                }

                Refresh();
            }

            GetViewport().SetInputAsHandled();
            return;
        }

        if (typing && key.Unicode >= 32 && key.Keycode is not (Key.Enter or Key.KpEnter or Key.Tab or Key.Escape or Key.Up or Key.Down or Key.Left or Key.Right) && !key.CtrlPressed)
        {
            string current = _row == Row.Given ? _given : _family;
            if (current.Length < HeroSetup.MaxNameLength)
            {
                current += char.ConvertFromUtf32((int)key.Unicode);
                if (_row == Row.Given)
                {
                    _given = current;
                }
                else
                {
                    _family = current;
                }

                Refresh();
            }

            GetViewport().SetInputAsHandled();
            return;
        }

        switch (key.Keycode)
        {
            case Key.Escape:
                CampaignHandoff.ClearHeroChoice();
                SceneFade.Go(GetTree(), Main.TitleScenePath);
                break;
            case Key.Tab:
                ShowTab(1 - _tab);
                break;
            case Key.Enter or Key.KpEnter:
                SetOut();
                break;
            case Key.Up:
                Move(-1);
                break;
            case Key.Down:
                Move(1);
                break;
            case Key.Pageup when _tab == 1:
                _pick = Math.Max(0, _pick - PickRows);
                Refresh();
                break;
            case Key.Pagedown when _tab == 1:
                _pick = Math.Min(Math.Max(0, _candidates.Count - 1), _pick + PickRows);
                Refresh();
                break;
            case Key.Left when _tab == 0:
                Adjust(key.ShiftPressed ? -5 : -1);
                break;
            case Key.Right when _tab == 0:
                Adjust(key.ShiftPressed ? 5 : 1);
                break;
            case Key.F2 when _tab == 0:
                RandomizeAll();
                Refresh();
                break;
            case Key.F3 when _tab == 0:
                RollLooks();
                GameAudio.Play("bookFlip2", -10f, 100);
                Refresh();
                break;
            default:
                return;
        }

        GetViewport().SetInputAsHandled();
    }

    // ---------------------------------------------------------------- state

    private static CampaignSetup BuildSetup(ContentDatabase content, string scenario, ulong seed)
    {
        ContentId scenarioId = CampaignSetup.ScenarioId(scenario);
        return scenarioId == CampaignSetup.BorderWarScenario
            ? CampaignSetup.BorderWar(content, seed, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"))
            : CampaignSetup.FromScenario(content, scenarioId, seed);
    }

    private Culture Current => _cultures[Math.Clamp(_culture, 0, _cultures.Count - 1)];

    private int Points => _abilities.Sum();

    private void RollNames()
    {
        var random = new DeterministicRandom(_names.NextUInt64());
        (_family, _given) = CommanderDraft.Name(Current, random);
    }

    private void RefreshOrigins()
    {
        _origins.Clear();
        if (Drafting)
        {
            var post = _setup!.Armies.First(a => a.Faction == CampaignHandoff.DraftCourt);
            _origins.Add(_setup.Regions.First(r => r.Id == post.Region));
            _origin = 0;
            return;
        }
        foreach (Region region in _setup!.Regions)
        {
            if (region.Kind == RegionKind.Land && region.Culture == Current.Id)
            {
                _origins.Add(region);
            }
        }

        if (_origins.Count == 0)
        {
            _origins.AddRange(_setup.Regions.Where(r => r.Kind == RegionKind.Land));
        }

        _origin = Math.Clamp(_origin, 0, Math.Max(0, _origins.Count - 1));
    }

    private void RandomizeAll()
    {
        _culture = _names.NextInt(_cultures.Count);
        _sex = _names.NextInt(2) == 0 ? Sex.Male : Sex.Female;
        _age = 16 + _names.NextInt(20);
        var focus = (Ability)_names.NextInt(Character.AbilityCount);
        CommanderDraft.Train(focus, _names).CopyTo(_abilities, 0);
        (_traitA, _traitB) = CommanderDraft.Temperament(focus, _names);
        RollNames();
        RollLooks();
        RefreshOrigins();
        _origin = _origins.Count == 0 ? 0 : _names.NextInt(_origins.Count);
        GameAudio.Play("bookFlip2", -10f, 100);
    }

    private void Move(int delta)
    {
        if (_tab == 0)
        {
            int count = Enum.GetValues<Row>().Length;
            _row = (Row)(((int)_row + delta + count) % count);
        }
        else if (_candidates.Count > 0)
        {
            _pick = Math.Clamp(_pick + delta, 0, _candidates.Count - 1);
        }

        GameAudio.Play("tick_001", -16f, 40);
        Refresh();
    }

    private void Adjust(int delta)
    {
        switch (_row)
        {
            case Row.Given or Row.Family:
                RollNames();
                break;
            case Row.Culture when Drafting:
                return;
            case Row.Culture:
                _culture = (_culture + Math.Sign(delta) + _cultures.Count) % _cultures.Count;
                RollNames();
                RefreshOrigins();
                break;
            case Row.Sex:
                _sex = _sex == Sex.Male ? Sex.Female : Sex.Male;
                break;
            case Row.Age:
                _age = Math.Clamp(_age + delta, HeroSetup.MinAge, HeroSetup.MaxAge);
                break;
            case Row.Valour or Row.Wisdom or Row.Command or Row.Governance or Row.Charm:
                int a = (int)_row - (int)Row.Valour;
                int next = Math.Clamp(_abilities[a] + delta, HeroSetup.MinStart, HeroSetup.MaxStart);
                if (next > _abilities[a] && Points + (next - _abilities[a]) > HeroSetup.PointBudget)
                {
                    next = _abilities[a] + Math.Max(0, HeroSetup.PointBudget - Points);
                }

                _abilities[a] = next;
                break;
            case Row.TraitA:
                _traitA = NextTrait(_traitA, _traitB, Math.Sign(delta));
                break;
            case Row.TraitB:
                _traitB = NextTrait(_traitB, _traitA, Math.Sign(delta));
                break;
            case Row.Origin when _origins.Count > 0:
                _origin = (_origin + Math.Sign(delta) + _origins.Count) % _origins.Count;
                break;
            case Row.Look when Gallery().Count > 0:
                _face = Wrap(_face + Math.Sign(delta), Gallery().Count);
                _tone = 0;
                break;
            case Row.Shape when Gallery().Count > 0:
                _tone = Wrap(_tone + Math.Sign(delta), Gallery()[Wrap(_face, Gallery().Count)].Tones.Count);
                break;
            case Row.Look:
                _lookGene = (_lookGene + Math.Sign(delta) + Looks.GeneCount) % Looks.GeneCount;
                break;
            case Row.Shape:
            {
                int count = Math.Max(1, PoolOf((LookGene)_lookGene).Length);
                _lookPick[_lookGene] = (_lookPick[_lookGene] + Math.Sign(delta) + count) % count;
                break;
            }
            default:
                break;
        }

        GameAudio.Play("tick_001", -16f, 40);
        Refresh();
    }

    private static CharacterTrait NextTrait(CharacterTrait trait, CharacterTrait other, int step)
    {
        int count = TraitCount;
        int at = (int)trait;
        do
        {
            at = (at + step + count) % count;
        }
        while (at == (int)other);
        return (CharacterTrait)at;
    }

    private HeroSetup MakeSetup() => new()
    {
        GivenName = _given.Trim(),
        FamilyName = _family.Trim(),
        Culture = Current.Id,
        Sex = _sex,
        Age = _age,
        Abilities = _abilities.ToArray(),
        TraitA = _traitA,
        TraitB = _traitB,
        Origin = _origins.Count > 0 ? _origins[_origin].Id : null,
        Silver = StartingSilver,
        Looks = LookVariants(),
    };

    // ---------------------------------------------------------------- the face

    /// <summary>The pool the face parts of a gene are picked from for the culture and sex being made.</summary>
    private string[] PoolOf(LookGene gene) =>
        FaceArt.Book is { } book ? FaceComposer.Pool(book.Style(Current.Id.Value), gene, _sex == Sex.Male) : Array.Empty<string>();

    /// <summary>A fresh face: every feature drawn at random from the culture's pools.</summary>
    private void RollLooks()
    {
        _face = _names.NextInt(1 << 16);
        _tone = _names.NextInt(3) == 0 ? _names.NextInt(6) : 0;
        for (int g = 0; g < Looks.GeneCount; g++)
        {
            _lookPick[g] = _names.NextInt(Math.Max(1, PoolOf((LookGene)g).Length));
        }
    }

    /// <summary>The variant of every gene that shows the picked feature, as the setup hands it to the world.</summary>
    private int[] LookVariants()
    {
        if (PickedBust() is int picked && FaceArt.LooksFor(Current.Id.Name, Template(), picked) is { } chosen)
        {
            return chosen;
        }

        var variants = new int[Looks.GeneCount];
        for (int g = 0; g < Looks.GeneCount; g++)
        {
            int count = PoolOf((LookGene)g).Length;
            variants[g] = count == 0 ? -1 : FaceComposer.VariantFor((LookGene)g, _lookPick[g] % count, count);
        }

        return variants;
    }

    /// <summary>The painted faces of the culture's bank for the sex and age being made.</summary>
    private IReadOnlyList<FaceArt.BankFace> Gallery() => FaceArt.Gallery(Current.Id.Name, _sex == Sex.Female, _age);

    private static int Wrap(int value, int count) => count <= 0 ? 0 : ((value % count) + count) % count;

    /// <summary>The bank index of the picked face in the picked colouring, or null when the culture has no bank.</summary>
    private int? PickedBust()
    {
        IReadOnlyList<FaceArt.BankFace> gallery = Gallery();
        if (gallery.Count == 0)
        {
            return null;
        }

        IReadOnlyList<int> tones = gallery[Wrap(_face, gallery.Count)].Tones;
        return tones[Wrap(_tone, tones.Count)];
    }

    /// <summary>The person being made, without looks yet, as the face matcher sees them.</summary>
    private FaceSubject Template() => new()
    {
        Looks = new Looks(),
        Culture = Current.Id.Value,
        Palette = FaceSubjects.PaletteOf(Current),
        Male = _sex == Sex.Male,
        Age = _age,
        Plain = true,
    };

    private Texture2D? FacePreview()
    {
        if (PickedBust() is int picked && FaceArt.GalleryBust(Current.Id.Name, picked, _age) is { } bust)
        {
            return bust;
        }

        var looks = new Looks();
        int[] variants = LookVariants();
        for (int g = 0; g < Looks.GeneCount; g++)
        {
            looks.SetBoth((LookGene)g, Math.Max(0, variants[g]));
        }

        return FaceArt.Preview(new FaceSubject
        {
            Looks = looks,
            Culture = Current.Id.Value,
            Palette = FaceSubjects.PaletteOf(Current),
            Male = _sex == Sex.Male,
            Age = _age,
            Plain = true,
        }, Current.Id.Name);
    }

    private string LookText()
    {
        IReadOnlyList<FaceArt.BankFace> gallery = Gallery();
        return gallery.Count > 0
            ? Loc.F("얼굴 {0}/{1}", Wrap(_face, gallery.Count) + 1, gallery.Count)
            : GeneName((LookGene)_lookGene);
    }

    private string ShadeText()
    {
        IReadOnlyList<FaceArt.BankFace> gallery = Gallery();
        if (gallery.Count > 0)
        {
            int count = gallery[Wrap(_face, gallery.Count)].Tones.Count;
            int tone = Wrap(_tone, count);
            return tone == 0 ? Loc.T("그린 그대로") : Loc.F("물들임 {0}/{1}", tone, count - 1);
        }

        int pool = Math.Max(1, PoolOf((LookGene)_lookGene).Length);
        return $"{_lookPick[_lookGene] % pool + 1}/{pool}";
    }

    private static string GeneName(LookGene gene) => gene switch
    {
        LookGene.Skin => Loc.T("피부색"),
        LookGene.HairColour => Loc.T("머리색"),
        LookGene.EyeColour => Loc.T("눈동자"),
        LookGene.Face => Loc.T("얼굴형"),
        LookGene.Eyes => Loc.T("눈매"),
        LookGene.Brows => Loc.T("눈썹"),
        LookGene.Nose => Loc.T("코"),
        LookGene.Mouth => Loc.T("입"),
        LookGene.Hair => Loc.T("머리모양"),
        LookGene.Beard => Loc.T("수염"),
        LookGene.Mark => Loc.T("점과 주근깨"),
        _ => Loc.T("장신구"),
    };

    // A founding commander receives a fixed culture and posting, unlike a roaming hero.
    internal bool Drafting => CampaignHandoff.DraftCourt >= 0;
    private bool PreviewReady => Drafting || _preview is not null || _previewTask is { IsCompletedSuccessfully: true };

    private void EnsurePreview()
    {
        if (_preview is not null)
        {
            return;
        }

        if (_previewTask is { IsFaulted: true } or null)
        {
            _previewTask = null;
            _preview = CampaignWorld.Create(_setup!.WithOfficerTraining());
        }
        else if (_previewTask.IsCompletedSuccessfully)
        {
            _preview = _previewTask.Result;
            _previewTask = null;
        }
        else
        {
            return;
        }

        _candidates.Clear();
        foreach (Character person in _preview.People)
        {
            if (person.IsAlive && person.IsAdultAt(_preview.Day, _preview.DaysPerYear) && person.Post is not (CharacterPost.Child or CharacterPost.Prisoner))
            {
                _candidates.Add(person);
            }
        }

        _candidates.Sort((a, b) => Score(b).CompareTo(Score(a)));
        _pick = 0;
    }

    // The free people come first: a drifter's road is the fullest; a ruler's realm is still run by their court.
    /// <summary>Order of the pick list: ability and fame, with the free drifters first since the hero's rise begins on the road.</summary>
    private static int Score(Character person) => person.AbilitySum + person.Fame * 2 + (person.Post == CharacterPost.Drifter ? 60 : 0);

    private bool _settingOut;

    private void SetOut()
    {
        if (_settingOut || SceneFade.Busy) return;
        if (_tab == 0)
        {
            HeroSetup hero = MakeSetup();
            if (Drafting && Points != HeroSetup.PointBudget)
            {
                Notice(Loc.F("능력 점수 {0}점을 더 배분하세요", HeroSetup.PointBudget - Points));
                return;
            }
            if (Drafting && hero.GivenName.Concat(hero.FamilyName).Any(c => char.IsControl(c) || char.IsSurrogate(c)))
            {
                Notice(Loc.T("장수 이름을 다시 확인하세요"));
                return;
            }
            if (hero.Validate(_content!) is { } why)
            {
                Notice(why switch
                {
                    "name" => Loc.T("이름을 적어야 한다 (16자까지)"),
                    "family" => Loc.T("가문 이름을 적어야 한다 (16자까지)"),
                    "points" => Loc.F("능력치 합이 {0}을 넘는다", HeroSetup.PointBudget),
                    "traits" => Loc.T("두 성품이 같다"),
                    "age" => Loc.T("나이는 열여섯에서 예순 사이"),
                    _ => Loc.T("이대로는 길을 나설 수 없다"),
                });
                GameAudio.Play("error_001", -10f, 100);
                return;
            }

            CampaignHandoff.HeroSetup = hero;
            CampaignHandoff.HeroPick = -1;
        }
        else
        {
            if (_candidates.Count == 0)
            {
                return;
            }

            CampaignHandoff.HeroSetup = null;
            CampaignHandoff.HeroPick = _candidates[_pick].Id;
        }

        CampaignHandoff.Scenario = _scenario;
        CampaignHandoff.Seed = _seed;
        CampaignHandoff.PreparedMap?.Dispose();
        CampaignHandoff.PreparedMap = _preparedMap;
        _preparedMap = null;
        CampaignHandoff.Run = null;
        GameAudio.Play("confirmation_001", -8f, 100);
        _settingOut = true;
        // SetInputAsHandled still needs this node's viewport this frame.
        if (_vista is not null && !UiFx.Still)
            Callable.From(() => _vista.CarryTo(Main.CampaignScenePath)).CallDeferred();
        else SceneFade.Go(GetTree(), Main.CampaignScenePath);
    }

    private void Notice(string text)
    {
        if (_notice is not null)
        {
            _notice.Text = text;
            _noticeLeft = 4;
            _hint!.Visible = false;
        }
    }

    // ---------------------------------------------------------------- view

    /// <summary>
    /// The film strip under the portrait: the faces either side of the picked one, small, to click through the bank.
    /// </summary>
    private void BuildStrip()
    {
        if (_strip is not null)
        {
            _createPanel!.RemoveChild(_strip);
            _strip.QueueFree();
            _strip = null;
        }
        IReadOnlyList<FaceArt.BankFace> gallery = Gallery();
        if (gallery.Count < 2 || _createPanel is null)
        {
            return;
        }

        _strip = new Control { Position = new Vector2(132, 240), Size = new Vector2(88, 32), MouseFilter = Control.MouseFilterEnum.Pass };
        _createPanel.AddChild(_strip);
        int at = Wrap(_face, gallery.Count);
        for (int k = -1; k <= 1; k++)
        {
            int face = Wrap(at + k, gallery.Count);
            Texture2D? bust = FaceArt.GalleryThumb(Current.Id.Name, gallery[face].Tones[0]);
            var cell = Widgets.Panel(k == 0 ? "card_selected" : "well", new Vector2(2 + (k + 1) * 29, 0), new Vector2(27, 32));
            cell.MouseFilter = Control.MouseFilterEnum.Stop;
            cell.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
            if (bust is not null)
            {
                cell.AddChild(new TextureRect
                {
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    Texture = bust,
                    Position = new Vector2(2, 1),
                    Size = new Vector2(23, 29),
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    Modulate = k == 0 ? Colors.White : new Color(1, 1, 1, 0.6f),
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                });
            }

            int step = k;
            cell.GuiInput += input =>
            {
                if (step != 0 && input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    _row = Row.Look;
                    Adjust(step);
                }
            };
            _strip.AddChild(cell);
        }
    }

    private static string Bar(int value) => value.ToString(CultureInfo.InvariantCulture);

    private string StrengthText(Ability? chosen = null)
    {
        int best = 0;
        for (int i = 1; i < _abilities.Length; i++)
        {
            if (_abilities[i] > _abilities[best])
            {
                best = i;
            }
        }

        return (chosen ?? (Ability)best) switch
        {
            Ability.Valour => Loc.T("싸움에 능하다: 결투와 전장에서 빛나고, 산적 사냥으로 이름을 얻기 쉽다."),
            Ability.Wisdom => Loc.T("머리가 좋다: 서당과 관아의 일, 계략과 가르침에 유리하다."),
            Ability.Command => Loc.T("사람을 부릴 줄 안다: 부대를 일으켜 의뢰를 받는 길이 열려 있다."),
            Ability.Governance => Loc.T("살림에 밝다: 사업을 열고 고을을 다스리는 데 유리하다."),
            _ => Loc.T("사람을 끈다: 길벗과 혼사, 장터와 노름판에서 유리하다."),
        };
    }

    private static string TraitText(CharacterTrait trait) => trait switch
    {
        CharacterTrait.Brave => Loc.T("무가 계속 오르고 앞장서 싸운다"),
        CharacterTrait.Cautious => Loc.T("쉽게 떠나지도 넘어오지도 않고 지가 조금씩 오른다"),
        CharacterTrait.Loyal => Loc.T("충성이 높고 주군을 저버리지 않는다"),
        CharacterTrait.Ambitious => Loc.T("자리를 바라며 작은 궁정에 오래 머물지 않는다"),
        CharacterTrait.Greedy => Loc.T("은에 움직이고 빈 곳간에 토라진다"),
        CharacterTrait.Scholarly => Loc.T("늙도록 지가 오른다"),
        CharacterTrait.Charming => Loc.T("매가 오르고 사람들이 빨리 마음을 연다"),
        CharacterTrait.Cruel => Loc.T("포로를 베어도 체면을 잃지 않는다"),
        CharacterTrait.Pious => Loc.T("충성이 한결같고 포로가 죽으면 슬퍼한다"),
        CharacterTrait.Wanderer => Loc.T("편한 궁정도 두고 길로 나설 수 있다"),
        CharacterTrait.Stubborn => Loc.T("충성이 어느 쪽으로도 더디 움직인다"),
        CharacterTrait.Kind => Loc.T("궁정의 사랑을 받고 포로가 죽으면 마음이 꺾인다"),
        _ => string.Empty,
    };

    private void RefreshPick()
    {
        EnsurePreview();
        string[] header = { Loc.T("이름"), Loc.T("세력"), Loc.T("자리"), Loc.T("무 지 통 정 매"), Loc.T("명성") };
        for (int c = 0; c < header.Length; c++)
        {
            _pickRows[0][c].Text = header[c];
        }

        _pick = Math.Clamp(_pick, 0, Math.Max(0, _candidates.Count - 1));
        _pickMarker!.Visible = _candidates.Count > 0;
        if (_pick < _scroll)
        {
            _scroll = _pick;
        }
        else if (_pick >= _scroll + PickRows)
        {
            _scroll = _pick - PickRows + 1;
        }

        if (_preview is null)
        {
            // Still being made: say so on the first row and come back when it is done.
            for (int i = 1; i <= PickRows; i++)
            {
                foreach (Label cell in _pickRows[i])
                {
                    cell.Text = string.Empty;
                }
            }

            _pickRows[1][0].Text = Loc.T("세상을 짓는 중…");
            return;
        }

        CampaignWorld world = _preview;
        _resident!.Visible = _candidates.Count != 0;
        if (_candidates.Count != 0)
        {
            Character who = _candidates[_pick];
            if (_drawnResident != who.Id)
            {
                _drawnResident = who.Id;
                _residentFace!.Texture = PortraitArt.ForCharacter(world, who, who.Id, PortraitWidth);
            }
            Region? home = (uint)who.Region < world.RegionCount ? world.RegionData(who.Region) : null;
            _vista?.Visit(home);
            _residentPlace!.Text = home?.Names.Local() ?? "—";
            _residentName!.Text = who.Shown();
            string age = Loc.F("{0}살", who.AgeAt(world.Day, world.DaysPerYear));
            _residentLife!.Text = $"{_content!.GetCulture(who.Culture).Names.Local()}    {PeopleText.Post(who.Post)}    {age}";
        }
        _pickMarker.Position = new Vector2(5, 8 + (_pick - _scroll + 1) * 13);
        for (int i = 0; i < PickRows; i++)
        {
            int at = _scroll + i;
            List<Label> row = _pickRows[i + 1];
            Control hit = _pickHits[i];
            hit.Visible = at < _candidates.Count;
            if (at >= _candidates.Count)
            {
                foreach (Label cell in row)
                {
                    cell.Text = string.Empty;
                }

                continue;
            }

            Character p = _candidates[at];
            string faction = p.Faction >= 0 ? world.Factions[p.Faction].Names.Local() : Loc.T("재야");
            string[] cells =
            {
                p.Shown(), faction, PeopleText.Post(p.Post),
                $"{p.Get(Ability.Valour),2} {p.Get(Ability.Wisdom),2} {p.Get(Ability.Command),2} {p.Get(Ability.Governance),2} {p.Get(Ability.Charm),2}",
                p.Fame.ToString(CultureInfo.InvariantCulture),
            };
            string description = $"{cells[0]}    {faction}    {Loc.T("은전")} {p.Silver}\n{PeopleText.Traits(p)}";
            hit.AccessibilityName = description;
            if (at == _pick) _residentDetails!.Text = description;
            Color colour = at == _pick ? UiPalette.GoldHi : p.Post == CharacterPost.Drifter ? UiPalette.Cream : UiPalette.CreamLo;
            for (int c = 0; c < cells.Length; c++)
            {
                row[c].Text = cells[c];
                row[c].AddThemeColorOverride("font_color", colour);
            }
        }
    }
}
