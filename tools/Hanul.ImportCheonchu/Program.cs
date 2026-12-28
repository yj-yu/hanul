using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

if (args.Length != 3 || args[0] != "--offline-170")
{
    Console.Error.WriteLine("dotnet run --project tools/Hanul.ImportCheonchu -- --offline-170 original.hsav new.hsav");
    Console.Error.WriteLine("Only for known offline saves through round 170. Never convert main, gateward-145 or already converted saves.");
    return 2;
}

try
{
    byte[] original = File.ReadAllBytes(args[1]);
    ContentDatabase content = ContentDatabase.LoadDirectory("content");
    byte[] converted = CampaignSaveFile.ConvertOfflineCheonchu(content, original);
    using (var output = new FileStream(args[2], FileMode.CreateNew, FileAccess.Write, FileShare.None))
    {
        output.Write(converted);
    }
    Console.WriteLine($"Saved {args[2]}");
    return 0;
}
catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ContentException or ArgumentException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
