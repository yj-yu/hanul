using Xunit;

namespace Hanul.Sim.Tests;

// The Godot client is built separately. Scope its source checks to the named block,
// even when another member is inserted below it or moved to a different partial.
internal static class ClientSource
{
    internal static string CampaignMethod(string file, string declaration)
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign", file))
            .Replace("\r\n", "\n");
        return Block(source, declaration, file);
    }

    internal static string Block(string source, string declaration, string? file = null)
    {
        file ??= source.Split('\n', 2)[0];
        int start = source.IndexOf(declaration, StringComparison.Ordinal);
        Assert.True(start >= 0 && start == source.LastIndexOf(declaration, StringComparison.Ordinal),
            $"Expected a unique declaration in {file}: {declaration}");

        // Block-bodied members end at the same indentation as their declaration.
        string indent = source[(source.LastIndexOf('\n', start) + 1)..start];
        Assert.True(string.IsNullOrWhiteSpace(indent), $"Use the start of the declaration in {file}: {declaration}");
        string close = "\n" + indent + "}";
        int open = source.IndexOf("\n" + indent + "{", start, StringComparison.Ordinal);
        Assert.True(open > start && !source[start..open].Contains(';'), $"Missing opening brace in {file}: {declaration}");
        int end = source.IndexOf(close, open, StringComparison.Ordinal);
        Assert.True(end > open,
            $"Missing closing brace in {file}: {declaration}");
        return source[start..(end + close.Length)];
    }

    internal static void AssertOnce(string source, string text)
    {
        Assert.Contains(text, source);
        Assert.Equal(source.IndexOf(text, StringComparison.Ordinal), source.LastIndexOf(text, StringComparison.Ordinal));
    }

    internal static void InOrder(string method, params string[] steps)
    {
        int start = 0;
        foreach (string step in steps)
        {
            int index = method.IndexOf(step, start, StringComparison.Ordinal);
            Assert.True(index >= 0, $"Expected '{step}' after position {start} in {method.Split('\n', 2)[0]}");
            start = index + step.Length;
        }
    }
}
