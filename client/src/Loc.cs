using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// Player-facing text in the chosen language. The Korean source string is the key, gettext style: code writes
/// <c>Loc.T("나가기")</c> or <c>Loc.F("{0}에게 {1}", a, b)</c>, Korean play shows it as written, and English play
/// looks it up in <c>assets/i18n/ui.csv</c> (columns <c>ko,en</c>). The table is also registered with Godot's
/// <see cref="TranslationServer"/>, so controls that auto-translate follow the same choice. Content text
/// (<see cref="LocalizedText"/>) comes through <see cref="Of"/>, generated names through <see cref="Name"/>.
/// </summary>
public static class Loc
{
    public const string Korean = "ko";
    public const string English = "en";

    private const string SettingsPath = "user://settings.cfg";

    private static readonly Dictionary<string, string> _english = new(StringComparer.Ordinal);
    private static readonly HashSet<string> _missing = new(StringComparer.Ordinal);
    private static bool _loaded;
    private static string _language = Korean;

    /// <summary>Raised after <see cref="SetLanguage"/> changes the language, so open screens can rebuild.</summary>
    public static event Action? Changed;

    /// <summary>The languages a player can pick, in menu order, with the name each is shown by.</summary>
    public static IReadOnlyList<(string Code, string Name)> Languages { get; } = new[] { (Korean, "한국어"), (English, "English") };

    public static string Language
    {
        get
        {
            EnsureLoaded();
            return _language;
        }
    }

    public static bool IsEnglish => Language == English;

    /// <summary>The source string in the current language; a missing English line falls back to the Korean.</summary>
    public static string T(string korean)
    {
        if (!IsEnglish || string.IsNullOrEmpty(korean))
        {
            return korean;
        }

        if (_english.TryGetValue(korean, out string? english))
        {
            return english;
        }

        if (korean.Any(static letter => letter is >= '\uAC00' and <= '\uD7A3') && _missing.Add(korean))
        {
            GD.PushWarning($"[loc] no English for \"{korean}\"");
        }

        return korean;
    }

    /// <summary>
    /// <see cref="T"/> for a word whose English depends on where it stands, such as a short tab label: the table
    /// row is <c>[context] 한국어</c>, and without one the plain row is used.
    /// </summary>
    public static string C(string context, string korean)
    {
        if (!IsEnglish)
        {
            return korean;
        }

        return _english.TryGetValue("[" + context + "] " + korean, out string? english) ? english : T(korean);
    }

    /// <summary><see cref="T"/> of a composite-format template, filled with invariant-culture arguments.</summary>
    public static string F(string korean, params object?[] args) => string.Format(CultureInfo.InvariantCulture, T(korean), args);

    /// <summary>Content text in the current language.</summary>
    public static string Of(LocalizedText? text) => text is null ? string.Empty : IsEnglish ? text.En : text.Ko;

    /// <summary>A generated proper name (people, houses, places) in the current script.</summary>
    public static string Name(string? name) => string.IsNullOrEmpty(name) ? string.Empty : IsEnglish ? NameRoman.Romanize(name) : name;

    /// <summary>Switches language, saves the choice for the next launch and tells open screens.</summary>
    public static void SetLanguage(string language)
    {
        EnsureLoaded();
        language = language == English ? English : Korean;
        if (language == _language)
        {
            return;
        }

        _language = language;
        TranslationServer.SetLocale(language);
        var settings = new ConfigFile();
        settings.Load(SettingsPath);
        settings.SetValue("general", "language", language);
        settings.Save(SettingsPath);
        Changed?.Invoke();
    }

    /// <summary>Reads the saved language (or <c>--lang=en</c> on the command line) and the English table, once.</summary>
    public static void EnsureLoaded()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        LoadTable();
        string language = Korean;
        var settings = new ConfigFile();
        if (settings.Load(SettingsPath) == Error.Ok)
        {
            language = (string)settings.GetValue("general", "language", Korean);
        }

        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--lang=", StringComparison.Ordinal))
            {
                language = arg["--lang=".Length..];
            }
        }

        _language = language == English ? English : Korean;
        TranslationServer.SetLocale(_language);
    }

    private static string ReadCatalogue(string file)
    {
        using var stream = typeof(Loc).Assembly.GetManifestResourceStream("Hanul.Client." + file);
        if (stream != null)
        {
            using var catalogue = new StreamReader(stream, Encoding.UTF8);
            return catalogue.ReadToEnd();
        }

        string path = "res://assets/i18n/" + file;
        if (Godot.FileAccess.FileExists(path)) return Godot.FileAccess.GetFileAsString(path);
        GD.PushWarning($"[loc] missing {path}");
        return "";
    }

    private static void LoadTable()
    {
        // The watch is a separate catalogue so its phrases never replace rows in the base game.
        string csv = ReadCatalogue("ui.csv") + "\n" + ReadCatalogue("watch.csv");
        var translation = new Translation { Locale = English };
        // Godot falls back to English for a locale it has no table for, and auto-translates label text, so Korean
        // play needs its own (identity) table or every key would come out in English.
        var korean = new Translation { Locale = Korean };
        foreach (string[] row in ParseCsv(csv))
        {
            if (row.Length < 2 || row[0].Length == 0 || row[0] == "ko" || row[1].Length == 0)
            {
                continue;
            }

            string key = Unescape(row[0]);
            string value = Unescape(row[1]);
            _english[key] = value;
            translation.AddMessage(key, value);
            korean.AddMessage(key, key);
        }

        TranslationServer.AddTranslation(translation);
        TranslationServer.AddTranslation(korean);
    }

    /// <summary>Cells may carry a literal "\n" for a line break so every row stays on one line of the file.</summary>
    private static string Unescape(string cell) => cell.Replace("\\n", "\n", StringComparison.Ordinal);

    /// <summary>RFC 4180 rows: commas separate cells, double quotes wrap cells that hold commas or quotes.</summary>
    public static IEnumerable<string[]> ParseCsv(string text)
    {
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = false;
                    }
                }
                else
                {
                    cell.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                row.Add(cell.ToString());
                cell.Clear();
            }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                row.Add(cell.ToString());
                cell.Clear();
                yield return row.ToArray();
                row.Clear();
            }
            else
            {
                cell.Append(c);
            }
        }

        if (cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            yield return row.ToArray();
        }
    }
}

/// <summary>Shorthands so content text reads <c>unit.Names.Local()</c> wherever it is shown.</summary>
public static class LocalizedTextExtensions
{
    /// <summary>The text in the player's language.</summary>
    public static string Local(this LocalizedText text) => Loc.Of(text);
}

/// <summary>Generated names of people and houses in the player's script.</summary>
public static class NameExtensions
{
    /// <summary>The person's full name; English spells it in Latin letters, house and given name split by a space.</summary>
    public static string Shown(this Hanul.Sim.Campaign.People.Character person) => Loc.IsEnglish ? NameRoman.Person(person) : person.Name;

    public static string ShownGiven(this Hanul.Sim.Campaign.People.Character person) =>
        Loc.IsEnglish ? NameRoman.Romanize(person.GivenName, person.Culture.ToString()) : person.GivenName;

    public static string Shown(this Hanul.Sim.Campaign.People.House house) =>
        Loc.IsEnglish ? NameRoman.Romanize(house.Name, house.Culture.ToString()) : house.Name;

    /// <summary>The family a merchant house trades under, in the player's script.</summary>
    public static string Shown(this Hanul.Sim.Campaign.MerchantHouse house) =>
        Loc.IsEnglish ? NameRoman.Romanize(house.Family, house.Culture.ToString()) : house.Family;
}
