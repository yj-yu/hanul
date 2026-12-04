namespace Hanul.Sim.Campaign;

public enum AgeArchiveChange
{
    Unchanged,
    Recorded,
    Amended,
}

/// <summary>Reads and updates the annals on disk, retaining the previous readable copy.</summary>
public static class WorldLegacyFile
{
    public static WorldLegacy Read(string path, out bool recovered)
    {
        var (archive, fromBackup) = ReadAvailable(path);
        recovered = fromBackup;
        return archive ?? new WorldLegacy();
    }

    /// <summary>Adds an age to the latest archive on disk. If there is no archive yet, it can inherit earlier ages.</summary>
    public static WorldLegacy Record(string path, Func<WorldLegacy, AgeRecord> makeAge, WorldLegacy? inherited = null)
    {
        ArgumentNullException.ThrowIfNull(makeAge);
        return Update(path, archive =>
        {
            archive.Add(makeAge(archive));
            return AgeArchiveChange.Recorded;
        }, inherited).Archive;
    }

    /// <summary>Records a finished game or adds later testimony without replacing its existing ending.</summary>
    public static (WorldLegacy Archive, AgeArchiveChange Change) RecordConclusion(
        string path, CampaignWorld world, string key, string scenario, int playedHero, AgeEnding ending, ILegacyNames names) =>
        Update(path, archive => archive.RecordConclusion(world, key, scenario, playedHero, ending, names), inherited: null);

    private static (WorldLegacy Archive, AgeArchiveChange Change) Update(
        string path, Func<WorldLegacy, AgeArchiveChange> edit, WorldLegacy? inherited)
    {
        using var writeLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var (existing, fromBackup) = ReadAvailable(path);
        WorldLegacy archive = existing ?? (inherited is null ? new WorldLegacy() : WorldLegacy.FromBytes(inherited.ToBytes()));
        AgeArchiveChange change = edit(archive);
        if (change == AgeArchiveChange.Unchanged)
        {
            return (archive, change);
        }

        string temporary = path + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                output.Write(archive.ToBytes());
                output.Flush(flushToDisk: true);
            }

            WorldLegacy.FromBytes(File.ReadAllBytes(temporary));
            if (existing is not null && !fromBackup)
            {
                File.Replace(temporary, path, path + ".bak");
            }
            else
            {
                File.Move(temporary, path, overwrite: true);
            }
        }
        finally
        {
            File.Delete(temporary);
        }

        return (archive, change);
    }

    private static (WorldLegacy? Archive, bool Recovered) ReadAvailable(string path)
    {
        var (primary, primaryError) = ReadCopy(path);
        if (primary is not null)
        {
            return (primary, false);
        }

        var (backup, backupError) = ReadCopy(path + ".bak");
        if (backup is not null)
        {
            return (backup, true);
        }

        if (primaryError is not null || backupError is not null)
        {
            throw new InvalidDataException("No readable copy of the annals is available.", primaryError ?? backupError);
        }

        return (null, false);
    }

    private static (WorldLegacy? Archive, InvalidDataException? Error) ReadCopy(string path)
    {
        try
        {
            return (WorldLegacy.FromBytes(File.ReadAllBytes(path)), null);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return (null, null);
        }
        catch (InvalidDataException ex)
        {
            return (null, ex);
        }
    }
}
