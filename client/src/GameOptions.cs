using Godot;
using Hanul.Shared.Time;

namespace Hanul.Client;

/// <summary>
/// Display and sound options, kept in user://settings.cfg next to the language ([display] and [audio]) and applied
/// at start. The game opens in a window by default; full screen and borderless full screen are a switch away.
/// </summary>
public static class GameOptions
{
    private const string SettingsPath = "user://settings.cfg";
    private static bool _loaded;

    public enum ScreenMode
    {
        Windowed,
        Fullscreen,
        Borderless,
    }

    internal enum GraphicsMode
    {
        High,
        Balanced,
        Light,
    }

    /// <summary>Window sizes on offer: whole multiples of the 640×360 picture, so pixels stay square.</summary>
    public static IReadOnlyList<Vector2I> WindowSizes { get; } = new[] { new Vector2I(1280, 720), new Vector2I(1920, 1080), new Vector2I(2560, 1440) };

    public static ScreenMode Screen { get; set; } = ScreenMode.Windowed;

    public static int WindowSize { get; set; }

    public static bool VSync { get; set; } = true;

    /// <summary>Volumes from 0 to 10.</summary>
    public static int MasterVolume { get; set; } = 6;

    public static int MusicVolume { get; set; } = 4;

    public static int EffectsVolume { get; set; } = 5;

    /// <summary>Frame caps offered (0 = no cap); a laptop runs cooler and longer on 60 or 30.</summary>
    public static IReadOnlyList<int> FrameCaps { get; } = new[] { 0, 30, 60, 120, 144 };
    private const int LightDefaultFrameCapIndex = 2;

    /// <summary>Index into <see cref="FrameCaps"/>.</summary>
    public static int FrameCap { get; set; }

    /// <summary>Whether blows and blasts shake the battle camera (some players feel sick with it).</summary>
    public static bool ScreenShake { get; set; }

    internal static bool PhoneLeftHand { get; set; }

    /// <summary>Reduce automatic camera turns and travel effects.</summary>
    public static bool ReduceCameraMotion { get; set; }

    /// <summary>
    /// Light graphics for weak or integrated GPUs: no cast shadows or relight on the map, no bloom or tilt-shift blur,
    /// half the map's caravans, ships and birds and half the battle particles. Scenes read it when they open.
    /// </summary>
    public static bool LowGraphics
    {
        get => _lowGraphics;
        set
        {
            if (_lowGraphics == value)
            {
                return;
            }
            _lowGraphics = value;
            ApplyDirectionalShadowBudget();
            GraphicsQualityChanged?.Invoke();
        }
    }

    private static bool _lowGraphics;
    private static bool _balancedSpatial;
    internal static event Action? GraphicsQualityChanged;

    internal static GraphicsMode Graphics
    {
        get => LowGraphics ? GraphicsMode.Light : _balancedSpatial ? GraphicsMode.Balanced : GraphicsMode.High;
        set
        {
            if (Graphics == value)
            {
                return;
            }
            _lowGraphics = value == GraphicsMode.Light;
            _balancedSpatial = value == GraphicsMode.Balanced;
            ApplyDirectionalShadowBudget();
            GraphicsQualityChanged?.Invoke();
        }
    }

    internal static int SpatialRenderDensity => LowGraphics || _balancedSpatial ? 1 : 2;

    /// <summary>Days of campaign time between autosaves; 0 turns autosave off (saves before battles still happen).</summary>
    public static IReadOnlyList<int> AutosaveSteps { get; } = new[] { 5, 10, 30, 0 };

    /// <summary>Index into <see cref="AutosaveSteps"/>.</summary>
    public static int Autosave { get; set; } = 1;

    public static int AutosaveDays => AutosaveSteps[Autosave];

    /// <summary>The speed of the world clock a new or loaded war runs at once the player lets time flow (1 to 4).</summary>
    public static int ClockLevel { get; set; } = 1;

    /// <summary>What the world clock stops for by itself (Settings → 시간 흐름).</summary>
    public static AutoPauseKind AutoPause { get; set; } = AutoPauseRules.Defaults;

    private static int AllStops
    {
        get
        {
            int all = 0;
            foreach (AutoPauseKind kind in AutoPauseRules.All)
            {
                all |= (int)kind;
            }

            return all;
        }
    }

    public static string ScreenName(ScreenMode mode) => mode switch
    {
        ScreenMode.Fullscreen => Loc.T("전체 화면"),
        ScreenMode.Borderless => Loc.T("테두리 없는 전체 화면"),
        _ => Loc.T("창 모드"),
    };

    /// <summary>Reads the file once and applies it; a missing or damaged file leaves the defaults.</summary>
    public static void Load()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        // Until the player chooses, a software renderer or a PC's integrated graphics start light (Apple's own chips
        // carry the full look well).
        RenderingDevice.DeviceType adapter = RenderingServer.GetVideoAdapterType();
        LowGraphics = !OS.HasFeature("mobile") && (adapter == RenderingDevice.DeviceType.Cpu
            || (adapter == RenderingDevice.DeviceType.IntegratedGpu && OS.GetName() != "macOS"));
        FrameCap = LowGraphics ? LightDefaultFrameCapIndex : 0;
        var file = new ConfigFile();
        if (file.Load(SettingsPath) == Error.Ok)
        {
            Screen = (ScreenMode)Math.Clamp((int)file.GetValue("display", "screen", (int)ScreenMode.Windowed), 0, 2);
            WindowSize = Math.Clamp((int)file.GetValue("display", "window_size", 0), 0, WindowSizes.Count - 1);
            VSync = (bool)file.GetValue("display", "vsync", true);
            MasterVolume = Math.Clamp((int)file.GetValue("audio", "master", MasterVolume), 0, 10);
            MusicVolume = Math.Clamp((int)file.GetValue("audio", "music", MusicVolume), 0, 10);
            EffectsVolume = Math.Clamp((int)file.GetValue("audio", "effects", EffectsVolume), 0, 10);
            if ((int)file.GetValue("audio", "defaults", 1) < 2 && (MasterVolume, MusicVolume, EffectsVolume) == (8, 7, 8))
            {
                // Untouched volumes from before the quieter defaults: move them to the new ones once.
                (MasterVolume, MusicVolume, EffectsVolume) = (6, 4, 5);
            }
            PhoneLeftHand = (bool)file.GetValue("phone", "left_hand", false);
            ScreenShake = (bool)file.GetValue("display", "shake", false);
            ReduceCameraMotion = (bool)file.GetValue("display", "reduce_camera_motion", false);
            LowGraphics = (bool)file.GetValue("display", "low_graphics", LowGraphics);
            int defaultFrameCap = LowGraphics ? LightDefaultFrameCapIndex : 0;
            FrameCap = Math.Clamp((int)file.GetValue("display", "frame_cap", defaultFrameCap), 0, FrameCaps.Count - 1);
            _balancedSpatial = (bool)file.GetValue("display", "balanced_spatial", false);
            Autosave = Math.Clamp((int)file.GetValue("game", "autosave", 1), 0, AutosaveSteps.Count - 1);
            ClockLevel = Math.Clamp((int)file.GetValue("time", "speed", 1), 1, WorldClock.Levels);
            AutoPause = (AutoPauseKind)((int)file.GetValue("time", "auto_pause", (int)AutoPauseRules.Defaults) & AllStops);
        }

        Apply();
    }

    /// <summary>Writes the options, keeping whatever else the file holds (the language).</summary>
    public static void Save()
    {
        var file = new ConfigFile();
        file.Load(SettingsPath);
        file.SetValue("display", "screen", (int)Screen);
        file.SetValue("display", "window_size", WindowSize);
        file.SetValue("display", "vsync", VSync);
        file.SetValue("audio", "master", MasterVolume);
        file.SetValue("audio", "music", MusicVolume);
        file.SetValue("audio", "effects", EffectsVolume);
        file.SetValue("audio", "defaults", 2);
        file.SetValue("display", "frame_cap", FrameCap);
        file.SetValue("display", "shake", ScreenShake);
        file.SetValue("phone", "left_hand", PhoneLeftHand);
        file.SetValue("display", "reduce_camera_motion", ReduceCameraMotion);
        file.SetValue("display", "low_graphics", LowGraphics);
        file.SetValue("display", "balanced_spatial", _balancedSpatial);
        file.SetValue("game", "autosave", Autosave);
        file.SetValue("time", "speed", ClockLevel);
        file.SetValue("time", "auto_pause", (int)AutoPause);
        Error saved = file.Save(SettingsPath);
        if (saved != Error.Ok)
        {
            GD.PushWarning($"Could not save {SettingsPath}: {saved}");
        }
    }

    // What the window was last set to: changing a volume or the frame cap must not touch the window, because
    // re-setting its mode, size and v-sync makes it flash (on macOS every time).
    private static (ScreenMode Screen, int Size, bool VSync)? _appliedWindow;
    private static (int Size, bool Use16Bits)? _appliedDirectionalShadows;

    private static void ApplyDirectionalShadowBudget()
    {
        if (DisplayServer.GetName() == "headless")
        {
            return;
        }
        const string settings = "rendering/lights_and_shadows/directional_shadow/";
        int configuredSize = (int)ProjectSettings.GetSettingWithOverride(settings + "size");
        bool use16Bits = (bool)ProjectSettings.GetSettingWithOverride(settings + "16_bits");
        // Balanced uses the single-density spatial target too. Keep MSAA and
        // the moonlit pass, but avoid filling a high-density shadow atlas.
        // A lower project or platform limit always wins.
        int size = SpatialRenderDensity == 1 ? Math.Min(configuredSize, 2048) : configuredSize;
        var budget = (Size: size, Use16Bits: use16Bits);
        if (_appliedDirectionalShadows != budget)
        {
            _appliedDirectionalShadows = budget;
            RenderingServer.DirectionalShadowAtlasSetSize(size, use16Bits);
        }
    }

    public static void Apply()
    {
        Engine.MaxFps = FrameCaps[FrameCap];
        ApplyAudio();
        ApplyDirectionalShadowBudget();
        if (DisplayServer.GetName() == "headless" || OS.HasFeature("mobile") || TouchDeck.Portrait)
        {
            return;
        }

        var window = (Screen, WindowSize, VSync);
        if (_appliedWindow is { } applied && applied == window)
        {
            return;
        }

        bool vsyncChanged = _appliedWindow is not { } before || before.VSync != VSync;
        bool modeChanged = _appliedWindow is not { } was || was.Screen != Screen || was.Size != WindowSize;
        _appliedWindow = window;
        if (vsyncChanged)
        {
            DisplayServer.WindowSetVsyncMode(VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        }

        if (!modeChanged)
        {
            return;
        }

        switch (Screen)
        {
            case ScreenMode.Fullscreen:
                DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.ExclusiveFullscreen);
                break;
            case ScreenMode.Borderless:
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
                break;
            default:
                DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
                DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
                Vector2I size = FitToScreen(WindowSizes[Math.Clamp(WindowSize, 0, WindowSizes.Count - 1)]);
                DisplayServer.WindowSetSize(size);
                Rect2I usable = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen());
                DisplayServer.WindowSetPosition(usable.Position + (usable.Size - size) / 2);
                break;
        }

    }

    /// <summary>Linear 0..10 to decibels on the buses; 0 mutes.</summary>
    public static void ApplyAudio()
    {
        SetBus("Master", MasterVolume);
        GameAudio.MusicVolume = Db(MusicVolume);
        GameAudio.VolumeDb = Db(EffectsVolume);
    }

    private static void SetBus(string bus, int level)
    {
        int index = AudioServer.GetBusIndex(bus);
        if (index < 0)
        {
            return;
        }

        AudioServer.SetBusVolumeDb(index, Db(level));
        AudioServer.SetBusMute(index, level == 0);
    }

    private static float Db(int level) => level <= 0 ? -80f : Mathf.LinearToDb(level / 10f);

    /// <summary>Shrinks a window that would not fit the screen to the largest multiple of 640×360 that does.</summary>
    private static Vector2I FitToScreen(Vector2I wanted)
    {
        Vector2I usable = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen()).Size;
        int scale = Math.Max(1, Math.Min(Math.Min(usable.X / 640, usable.Y / 360), wanted.X / 640));
        return new Vector2I(640 * scale, 360 * scale);
    }
}
