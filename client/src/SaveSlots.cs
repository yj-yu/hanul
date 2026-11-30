using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client;

/// <summary>One save slot as the load list shows it: its key, and the header when the file could be read.</summary>
public sealed record SaveSlotInfo(string Key, string Label, CampaignSaveHeader? Header, string? Problem, long ModifiedUnix)
{
    public bool Empty => Header is null && Problem is null;
}

/// <summary>
/// The save files under user://saves: an autosave slot and numbered slots. A write goes to a temporary file first and
/// is then moved over the old one, so a crash mid-write never leaves a slot half written.
/// </summary>
public static class SaveSlots
{
    public const string Dir = "user://saves";
    public const string Auto = "auto";
    public const string Quick = "quick";
    public const int Manual = 4;
    private const string Extension = ".hsav";

    /// <summary>The slot keys in the order the menu lists them: the autosave, the quick save (F5), then 1..4.</summary>
    public static IReadOnlyList<string> Keys { get; } = BuildKeys();

    public static string LabelOf(string key) => key switch
    {
        Auto => Loc.T("자동 저장"),
        Quick => Loc.T("빠른 저장"),
        _ => Loc.F("{0}번 칸", key),
    };

    public static string PathOf(string key) => $"{Dir}/{key}{Extension}";

    /// <summary>Where the saves live on this computer, for the menu's footnote.</summary>
    public static string FolderOnDisk => ProjectSettings.GlobalizePath(Dir);

    public static IReadOnlyList<SaveSlotInfo> List()
    {
        var slots = new List<SaveSlotInfo>();
        foreach (string key in Keys)
        {
            slots.Add(Describe(key));
        }

        return slots;
    }

    public static SaveSlotInfo Describe(string key)
    {
        string path = PathOf(key);
        if (!Godot.FileAccess.FileExists(path))
        {
            return new SaveSlotInfo(key, LabelOf(key), null, null, 0);
        }

        long modified = (long)Godot.FileAccess.GetModifiedTime(path);
        try
        {
            byte[] bytes = Godot.FileAccess.GetFileAsBytes(path);
            return new SaveSlotInfo(key, LabelOf(key), CampaignSaveFile.ReadHeader(bytes), null, modified);
        }
        catch (InvalidDataException ex)
        {
            return new SaveSlotInfo(key, LabelOf(key), null, ex.Message, modified);
        }
    }

    /// <summary>The slot written most recently that can be opened, for "continue"; null when there is none.</summary>
    public static SaveSlotInfo? Latest()
    {
        SaveSlotInfo? best = null;
        foreach (SaveSlotInfo slot in List())
        {
            if (slot.Header is not null && (best is null || slot.ModifiedUnix > best.ModifiedUnix))
            {
                best = slot;
            }
        }

        return best;
    }

    /// <summary>Writes a slot; returns an error message, or null on success.</summary>
    public static string? Write(string key, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Error made = DirAccess.MakeDirRecursiveAbsolute(Dir);
        if (made != Error.Ok && made != Error.AlreadyExists)
        {
            return Loc.F("저장 폴더를 만들 수 없다 ({0})", made);
        }

        string path = PathOf(key);
        string temp = path + ".tmp";
        using (Godot.FileAccess? file = Godot.FileAccess.Open(temp, Godot.FileAccess.ModeFlags.Write))
        {
            if (file is null)
            {
                return Loc.F("파일을 열 수 없다 ({0})", Godot.FileAccess.GetOpenError());
            }

            file.StoreBuffer(data);
            if (file.GetError() != Error.Ok)
            {
                return Loc.F("다 쓰지 못했다 ({0}) · 디스크 공간을 확인하세요", file.GetError());
            }
        }

        // Read the new file back before it replaces anything: a short or unreadable write must never cost the old save.
        byte[] written = Godot.FileAccess.GetFileAsBytes(temp);
        if (written.Length != data.Length)
        {
            return Loc.T("저장한 파일이 온전하지 않다 · 디스크 공간을 확인하세요");
        }

        try
        {
            CampaignSaveFile.ReadHeader(written);
        }
        catch (InvalidDataException)
        {
            return Loc.T("저장한 파일이 온전하지 않다 · 디스크 공간을 확인하세요");
        }

        using DirAccess? dir = DirAccess.Open(Dir);
        if (dir is null)
        {
            return Loc.T("저장 폴더를 열 수 없다");
        }

        if (dir.FileExists(key + Extension))
        {
            // The slot's last good save stays beside it as .bak, so one bad write or crash never loses the war.
            if (dir.FileExists(key + Extension + BackupSuffix))
            {
                dir.Remove(key + Extension + BackupSuffix);
            }

            dir.Rename(key + Extension, key + Extension + BackupSuffix);
        }

        Error moved = dir.Rename(key + Extension + ".tmp", key + Extension);
        return moved == Error.Ok ? null : Loc.F("파일을 옮길 수 없다 ({0})", moved);
    }

    /// <summary>The slot's previous save, kept when a newer one replaced it, or null.</summary>
    public static byte[]? ReadBackup(string key)
    {
        string path = PathOf(key) + BackupSuffix;
        return Godot.FileAccess.FileExists(path) ? Godot.FileAccess.GetFileAsBytes(path) : null;
    }

    /// <summary>Set when a load fell back to a slot's previous save; the map shows it once and clears it.</summary>
    public static string? RecoveredNote { get; set; }

    private const string BackupSuffix = ".bak";

    public static byte[]? Read(string key)
    {
        string path = PathOf(key);
        return Godot.FileAccess.FileExists(path) ? Godot.FileAccess.GetFileAsBytes(path) : null;
    }

    public static void Delete(string key)
    {
        using DirAccess? dir = DirAccess.Open(Dir);
        if (dir is not null && dir.FileExists(key + Extension))
        {
            dir.Remove(key + Extension);
        }
    }

    /// <summary>"11-29 17:42" in the player's local time, for the slot's line.</summary>
    public static string Stamp(long unixSeconds)
    {
        if (unixSeconds <= 0)
        {
            return string.Empty;
        }

        DateTime local = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).LocalDateTime;
        return local.ToString("MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static List<string> BuildKeys()
    {
        var keys = new List<string> { Auto, Quick };
        for (int i = 1; i <= Manual; i++)
        {
            keys.Add(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return keys;
    }
}
