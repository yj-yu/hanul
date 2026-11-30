using System.Collections.Generic;
using System.Globalization;
using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// The player's achievements, kept in user://achievements.cfg across every campaign: the campaign screen hands it
/// the fresh chronicle events, it counts the player's own and writes the tally down when it changes.
/// </summary>
public static class Achievements
{
    private const string Path = "user://achievements.cfg";
    private static AchievementLedger? _ledger;

    /// <summary>The tally, read from disk the first time it is asked for.</summary>
    public static AchievementLedger Ledger(ContentDatabase content)
    {
        if (_ledger is not null)
        {
            return _ledger;
        }

        _ledger = new AchievementLedger(content);
        var file = new ConfigFile();
        if (file.Load(Path) == Error.Ok)
        {
            // One row per achievement: "id count unlocked", rows split by ';'.
            foreach (string row in ((string)file.GetValue("tally", "rows", string.Empty)).Split(';', System.StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = row.Split(' ');
                if (parts.Length == 3 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int count))
                {
                    _ledger.Restore(parts[0], count, parts[2] == "1");
                }
            }
        }

        return _ledger;
    }

    /// <summary>Counts the player's events (hero -1 when none, court -1 when none) and returns what they just unlocked.</summary>
    public static List<AchievementDef> Observe(ContentDatabase content, IReadOnlyList<CampaignEvent> events, int hero, int court)
    {
        if (events.Count == 0)
        {
            return new List<AchievementDef>();
        }

        AchievementLedger ledger = Ledger(content);
        string before = Signature(ledger);
        List<AchievementDef> unlocked = ledger.Observe(events, hero, court);
        if (Signature(ledger) != before)
        {
            Save(ledger);
        }

        return unlocked;
    }

    private static string Signature(AchievementLedger ledger)
    {
        var text = new System.Text.StringBuilder();
        foreach ((string id, int count, bool unlocked) in ledger.Export())
        {
            text.Append(id).Append(count).Append(unlocked ? '+' : '-');
        }

        return text.ToString();
    }

    private static void Save(AchievementLedger ledger)
    {
        var rows = new System.Text.StringBuilder();
        foreach ((string id, int count, bool unlocked) in ledger.Export())
        {
            rows.Append(id).Append(' ').Append(count.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(unlocked ? '1' : '0').Append(';');
        }

        var file = new ConfigFile();
        file.SetValue("tally", "rows", rows.ToString());
        file.Save(Path);
    }
}
