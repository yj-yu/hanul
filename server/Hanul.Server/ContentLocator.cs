namespace Hanul.Server;

/// <summary>Finds the content root: an explicit option, else a <c>content/</c> folder above the working directory or beside the binary.</summary>
public static class ContentLocator
{
    public static string Resolve(string? explicitRoot)
    {
        if (!string.IsNullOrEmpty(explicitRoot))
        {
            return Path.GetFullPath(explicitRoot);
        }

        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            string? dir = start;
            while (dir is not null)
            {
                string candidate = Path.Combine(dir, "content");
                if (File.Exists(Path.Combine(candidate, "core", "pack.json")))
                {
                    return candidate;
                }

                dir = Path.GetDirectoryName(dir);
            }
        }

        throw new DirectoryNotFoundException("No content folder found. Pass --content <dir>.");
    }
}
