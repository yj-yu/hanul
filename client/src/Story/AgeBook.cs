using System;
using System.IO;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>
/// 천추사 on this computer: the annals of every game the player finished, kept in user://annals.hleg, and the switch
/// that carries them into new worlds (on by default). A game is written in when a court wins it, when the played line
/// ends, or when the player lays the age down from the pause menu. Later testimony can be added to a finished age.
/// </summary>
public static class AgeBook
{
    private const string DefaultPath = "user://annals.hleg";
    private const string SettingsPath = "user://annals.cfg";
    private static WorldLegacy? _annals;
    private static bool? _carry;

    private static string? _path;

    /// <summary>The annals file: user://annals.hleg, or another for screenshot tooling (--annals=PATH).</summary>
    private static string FilePath
    {
        get
        {
            if (_path is null)
            {
                _path = DefaultPath;
                foreach (string arg in OS.GetCmdlineUserArgs())
                {
                    if (arg.StartsWith("--annals=", StringComparison.Ordinal))
                    {
                        _path = arg["--annals=".Length..];
                    }
                }
            }

            return _path;
        }
    }

    /// <summary>The annals as they stand (empty when nothing was ever recorded or the file is unreadable).</summary>
    public static WorldLegacy Annals
    {
        get
        {
            if (_annals is null)
            {
                try
                {
                    _annals = WorldLegacyFile.Read(ProjectSettings.GlobalizePath(FilePath), out bool recovered);
                    if (recovered)
                    {
                        GD.PushWarning($"The annals at {FilePath} were read from the backup.");
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    GD.PushWarning($"The annals at {FilePath} could not be read: {ex.Message}");
                    _annals = new WorldLegacy();
                }
            }

            return _annals;
        }
    }

    /// <summary>Whether new worlds are made with the annals.</summary>
    public static bool CarryIntoNewWorlds
    {
        get
        {
            if (_carry is null)
            {
                var file = new ConfigFile();
                _carry = file.Load(SettingsPath) != Error.Ok || (bool)file.GetValue("annals", "carry", true);
            }

            return _carry.Value;
        }
        set
        {
            _carry = value;
            var file = new ConfigFile();
            file.Load(SettingsPath);
            file.SetValue("annals", "carry", value);
            file.Save(SettingsPath);
        }
    }

    /// <summary>The annals a new world is made with, or null when there are none or the player switched them off.</summary>
    public static WorldLegacy? ForNewWorld() => CarryIntoNewWorlds && Annals.Ages.Count > 0 ? Annals : null;

    /// <summary>What tells this game apart from every other in the annals.</summary>
    public static string KeyOf(CampaignRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.AnnalsRunId is Guid id
            ? $"run/{id:N}"
            : $"{run.ScenarioKey}/{run.Setup.Seed}/{run.LeftCulture}/{run.RightCulture}/{run.PlayerFaction}";
    }

    /// <summary>Writes the game into the annals as it stands; returns an error message, or null when it worked.</summary>
    public static string? Record(CampaignRun run) => Write(run, conclusion: false).Error;

    /// <summary>Records the end of the age once, then adds matching testimony from later play.</summary>
    public static (AgeArchiveChange Change, string? Error) RecordConclusion(CampaignRun run) => Write(run, conclusion: true);

    private static (AgeArchiveChange Change, string? Error) Write(CampaignRun run, bool conclusion)
    {
        ArgumentNullException.ThrowIfNull(run);
        string path = ProjectSettings.GlobalizePath(FilePath);
        string key = KeyOf(run);
        int hero = run.HeroMode ? run.HeroId : -1;
        AgeEnding ending = WorldLegacy.EndingOf(run.World, run.LineEnded);
        var names = new ClientNames(run);
        try
        {
            if (conclusion)
            {
                var (archive, change) = WorldLegacyFile.RecordConclusion(path, run.World, key, run.ScenarioKey, hero, ending, names);
                _annals = archive;
                return (change, null);
            }

            AgeRecord age = WorldLegacy.Record(run.World, key, run.ScenarioKey, hero, ending, names);
            _annals = WorldLegacyFile.Record(path, _ => age);
            return (AgeArchiveChange.Recorded, null);
        }
        catch (InvalidDataException)
        {
            return (AgeArchiveChange.Unchanged, Loc.T("천추사 원본과 백업을 읽을 수 없다."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (AgeArchiveChange.Unchanged, ex.Message);
        }
    }

    /// <summary>The number the game would carry in the annals (its own if already written, else the next).</summary>
    public static int NumberOf(CampaignRun run)
    {
        string key = KeyOf(run);
        foreach (AgeRecord age in Annals.Ages)
        {
            if (age.Key == key)
            {
                return age.Number;
            }
        }

        return Annals.Ages.Count == 0 ? 1 : Annals.Ages[^1].Number + 1;
    }

    /// <summary>People and relics named in both tongues, the way the client shows them.</summary>
    private sealed class ClientNames : ILegacyNames
    {
        private readonly CampaignRun _run;

        public ClientNames(CampaignRun run)
        {
            _run = run;
        }

        public LocalizedText Person(Character person) => new() { Ko = person.Name, En = NameRoman.Person(person) };

        public LocalizedText Relic(Item item)
        {
            CampaignWorld world = _run.World;
            if (world.AgeRelicOf(item) is { } past && item.Title < 0)
            {
                return past.Relic.Names;
            }

            LocalizedText kind = world.ItemDefOf(item).Names;
            if (item.Title < 0 || item.Title >= world.RelicTitles.Count)
            {
                return kind;
            }

            LocalizedText title = world.RelicTitles[item.Title].Names;
            return new LocalizedText { Ko = Fill(title.Ko, english: false), En = Fill(title.En, english: true) };

            string Fill(string template, bool english) => SoulText.Fill(template, key => key switch
            {
                "region" => item.TitleSubject >= 0 && item.TitleSubject < world.RegionCount ? (english ? world.RegionData(item.TitleSubject).Names.En : world.RegionData(item.TitleSubject).Names.Ko) : null,
                "maker" or "holder" => world.CharacterById(item.TitleSubject) is { } who ? (english ? NameRoman.Person(who) : who.Name) : null,
                "house" => world.HouseById(item.TitleSubject) is { } house ? (english ? NameRoman.Romanize(house.Name, house.Culture.ToString()) : house.Name) : null,
                _ => null,
            });
        }
    }
}
