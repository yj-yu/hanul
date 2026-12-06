using System;
using System.Collections.Generic;
using Godot;
using Hanul.Shared.Presentation;

namespace Hanul.Client;

/// <summary>
/// Plays the game's sound effects from the CC0 Kenney packs under client/assets/audio/kenney through a small pool
/// of players, so overlapping hits do not cut each other off. Scenes call <see cref="Attach"/> once; every sound
/// is a name like "knifeSlice1" and a missing file only logs once, so audio never breaks a build or a run.
/// </summary>
public static class GameAudio
{
    private const string Root = "res://assets/audio/kenney/";
    private const int PoolSize = 10;
    private static readonly Dictionary<string, AudioStream?> Streams = new(StringComparer.Ordinal);
    private static readonly List<AudioStreamPlayer> Pool = new();
    private const string MusicRoot = "res://assets/audio/music/";
    private static AudioStreamPlayer? _music;
    private static AudioStreamOggVorbis? _musicStream;
    private static Tween? _musicFade;
    private static string? _musicName;
    private static readonly Dictionary<string, ulong> LastPlayed = new(StringComparer.Ordinal);
    private static Node? _host;
    private static bool _releaseHooked;
    private static int _next;
    private static uint _jitter = 2463534242u;

    /// <summary>Master volume in decibels; -80 is silence.</summary>
    public static float VolumeDb { get; set; }

    private static float _musicVolumeDb;
    private static float _musicBaseDb;

    /// <summary>Music volume in decibels, on top of each track's own level; changing it retunes the playing track.</summary>
    public static float MusicVolume
    {
        get => _musicVolumeDb;
        set
        {
            _musicVolumeDb = value;
            if (_music is not null && GodotObject.IsInstanceValid(_music))
            {
                _music.VolumeDb = _musicBaseDb + value;
            }
        }
    }

    /// <summary>Creates the player pool under <paramref name="host"/>; later calls re-home it when the old host is gone.</summary>
    public static void Attach(Node host)
    {
        ArgumentNullException.ThrowIfNull(host);
        // The headless Dummy driver has no output device. Do not start decoders for an inaudible run.
        if (DisplayServer.GetName() == "headless" && AudioServer.GetDriverName() == "Dummy")
        {
            return;
        }

        if (_host is not null && GodotObject.IsInstanceValid(_host) && _host.IsInsideTree())
        {
            return;
        }

        DetachPlayers();
        _host = host;
        host.TreeExiting += DetachPlayers;
        if (!_releaseHooked && host.IsInsideTree())
        {
            // Drop the cached streams when the game closes, so Godot does not report them as leaked.
            _releaseHooked = true;
            host.GetTree().Root.TreeExiting += Release;
        }
        for (int i = 0; i < PoolSize; i++)
        {
            // Always: the Esc menu pauses the tree but still clicks and keeps the music going.
            var player = new AudioStreamPlayer { Bus = "Master", ProcessMode = Node.ProcessModeEnum.Always };
            host.AddChild(player);
            Pool.Add(player);
        }
    }

    /// <summary>
    /// Plays a sound by file name (without ".ogg"). <paramref name="minGapMs"/> drops repeats of the same sound that
    /// come sooner than that; <paramref name="pitchSpread"/> randomises the pitch by up to that fraction so a hundred
    /// sword hits do not sound like one.
    /// </summary>
    public static void Play(string name, float volumeDb = 0f, int minGapMs = 0, float pitchSpread = 0f)
    {
        // Named builder/manor clicks must obey the same quiet policy as random UI clicks.
        if (AudioVoicePolicy.IsClickClip(name))
        {
            PlayClick(name, volumeDb, minGapMs, pitchSpread);
            return;
        }

        PlayCore(name, volumeDb, minGapMs, pitchSpread, mayInterrupt: true);
    }

    private static void PlayCore(string name, float volumeDb, int minGapMs, float pitchSpread, bool mayInterrupt, string? group = null)
    {
        if (Pool.Count == 0)
        {
            return;
        }

        // Enforce the quiet policy at the shared playback entry, including named builder clicks.
        (volumeDb, minGapMs, mayInterrupt, group) = AudioVoicePolicy.ForClip(name, volumeDb, minGapMs, mayInterrupt, group);
        ulong now = Time.GetTicksMsec();
        if (!AudioVoicePolicy.CanPlay(LastPlayed, name, group, now, minGapMs))
        {
            return;
        }

        AudioStream? stream = Stream(name);
        if (stream is null)
        {
            return;
        }

        // Reuse a free voice before cutting off a playing sound. Quiet UI clicks and walking sounds never steal a busy voice.
        Span<AudioVoicePolicy.VoiceState> voices = stackalloc AudioVoicePolicy.VoiceState[Pool.Count];
        for (int i = 0; i < Pool.Count; i++)
        {
            AudioStreamPlayer candidate = Pool[i];
            voices[i] = !GodotObject.IsInstanceValid(candidate) ? AudioVoicePolicy.VoiceState.Unavailable
                : candidate.Playing ? AudioVoicePolicy.VoiceState.Busy : AudioVoicePolicy.VoiceState.Free;
        }

        int selected = AudioVoicePolicy.Select(_next, voices, mayInterrupt);
        if (selected < 0)
        {
            return;
        }

        AudioVoicePolicy.RecordPlayed(LastPlayed, name, group, now);
        AudioStreamPlayer player = Pool[selected];
        _next = (selected + 1) % Pool.Count;
        player.Stop();
        player.Stream = stream;
        player.VolumeDb = VolumeDb + volumeDb;
        player.PitchScale = pitchSpread > 0f ? 1f + (NextUnit() * 2f - 1f) * pitchSpread : 1f;
        player.Play();
    }

    /// <summary>Quiet interface feedback with a shared cooldown across menus and buttons.</summary>
    public static void UiConfirm() => PlayClick("click_003", -20f, 180);

    private static void PlayClick(string name, float volumeDb, int minGapMs, float pitchSpread = 0f)
        => PlayCore(name, AudioVoicePolicy.ClickVolume(volumeDb), AudioVoicePolicy.ClickGap(minGapMs),
            pitchSpread, mayInterrupt: false, group: AudioVoicePolicy.ClickGroup);

    /// <summary>Plays a random variation; the minimum gap is shared across the family of sounds.</summary>
    public static void PlayOneOf(string prefix, int count, float volumeDb = 0f, int minGapMs = 0, float pitchSpread = 0f, int first = 1)
    {
        int pick = first + (int)(NextUnit() * count);
        string name = prefix + Math.Min(first + count - 1, pick).ToString(System.Globalization.CultureInfo.InvariantCulture);
        bool footstep = AudioVoicePolicy.IsFootstepFamily(prefix);
        PlayCore(name, footstep ? AudioVoicePolicy.FootstepVolume(volumeDb) : volumeDb,
            footstep ? AudioVoicePolicy.FootstepGap(minGapMs) : minGapMs, pitchSpread,
            mayInterrupt: !footstep, group: "one:" + prefix);
    }

    /// <summary>Plays a random interface variation, with one minimum gap for the whole family.</summary>
    public static void PlayInterface(string prefix, int count, float volumeDb = 0f, int minGapMs = 0)
    {
        int pick = 1 + (int)(NextUnit() * count);
        string name = $"{prefix}_{Math.Min(count, pick):000}";
        if (prefix == "click")
        {
            PlayClick(name, volumeDb, minGapMs);
            return;
        }

        PlayCore(name, volumeDb, minGapMs, 0f, mayInterrupt: true, group: "interface:" + prefix);
    }

    /// <summary>
    /// Starts a looping piece from assets/audio/music by file name on its own player; asking for the piece already
    /// playing only adjusts its volume. The player dies with the scene it was attached to, so music stops at a scene change.
    /// </summary>
    public static void PlayMusic(string name, float volumeDb = -10f)
    {
        if (_host is null || !GodotObject.IsInstanceValid(_host))
        {
            return;
        }

        if (_music is null || !GodotObject.IsInstanceValid(_music))
        {
            _music = new AudioStreamPlayer { Bus = "Master", ProcessMode = Node.ProcessModeEnum.Always };
            _host.AddChild(_music);
            _musicName = null;
        }

        if (_musicName == name && _music.Playing)
        {
            CancelMusicFade();
            _musicBaseDb = volumeDb;
            _music.VolumeDb = volumeDb + MusicVolume;
            return;
        }

        string path = MusicRoot + name + ".ogg";
        if (!Godot.FileAccess.FileExists(path))
        {
            GD.PushWarning($"Missing music {path}");
            return;
        }

        AudioStreamOggVorbis? stream = AudioStreamOggVorbis.LoadFromFile(path);
        if (stream is null)
        {
            GD.PushError($"Could not decode music {path}");
            return;
        }

        StopMusic();
        stream.Loop = true;
        _musicStream = stream;
        _music.Stream = stream;
        _musicBaseDb = volumeDb;
        _music.VolumeDb = volumeDb + MusicVolume;
        _music.Play();
        _musicName = name;
    }

    /// <summary>Brings the music down over <paramref name="seconds"/> and stops it; nothing happens when none plays.</summary>
    public static void FadeOutMusic(float seconds)
    {
        if (_music is null || !GodotObject.IsInstanceValid(_music) || !_music.Playing)
        {
            return;
        }

        CancelMusicFade();
        _musicFade = _music.CreateTween();
        _musicFade.TweenProperty(_music, "volume_db", MusicFadePolicy.TargetDb(_music.VolumeDb), seconds);
        _musicFade.TweenCallback(Callable.From(() =>
        {
            Tween? finished = _musicFade;
            _musicFade = null;
            StopMusic();
            finished?.Dispose();
        }));
    }

    public static void StopMusic()
    {
        CancelMusicFade();
        if (_music is not null && GodotObject.IsInstanceValid(_music))
        {
            _music.Stop();
            _music.Stream = null;
        }

        _musicStream?.Dispose();
        _musicStream = null;
        _musicName = null;
    }

    private static void CancelMusicFade()
    {
        if (_musicFade is { } fade)
        {
            if (GodotObject.IsInstanceValid(fade))
            {
                fade.Kill();
                fade.Dispose();
            }
            _musicFade = null;
        }
    }

    private static AudioStream? Stream(string name)
    {
        if (Streams.TryGetValue(name, out AudioStream? cached))
        {
            return cached;
        }

        AudioStream? stream = null;
        string path = Root + name + ".ogg";
        if (Godot.FileAccess.FileExists(path))
        {
            stream = AudioStreamOggVorbis.LoadFromFile(path);
            if (stream is null)
            {
                GD.PushError($"Could not decode sound {path}");
            }
        }
        else
        {
            GD.PushWarning($"Missing sound {path}");
        }

        Streams[name] = stream;
        return stream;
    }

    /// <summary>Stops everything and forgets the cached streams.</summary>
    public static void Release()
    {
        DetachPlayers();
        foreach (AudioStream? stream in Streams.Values)
        {
            stream?.Dispose();
        }
        Streams.Clear();
        LastPlayed.Clear();
    }

    private static void DetachPlayers()
    {
        if (_host is not null && GodotObject.IsInstanceValid(_host))
        {
            _host.TreeExiting -= DetachPlayers;
        }
        _host = null;
        foreach (AudioStreamPlayer player in Pool)
        {
            if (GodotObject.IsInstanceValid(player))
            {
                player.Stop();
                player.Stream = null;
            }
        }

        StopMusic();
        Pool.Clear();
        _music = null;
        _next = 0;
    }

    /// <summary>Presentation-only randomness (xorshift); the simulation never sees it.</summary>
    private static float NextUnit()
    {
        _jitter ^= _jitter << 13;
        _jitter ^= _jitter >> 17;
        _jitter ^= _jitter << 5;
        return (_jitter & 0xFFFFFF) / (float)0x1000000;
    }
}
