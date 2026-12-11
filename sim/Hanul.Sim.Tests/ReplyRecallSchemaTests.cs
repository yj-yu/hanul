using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class ReplyRecallSchemaTests
{
    private static string[] SchemaKinds()
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.RepoRoot,
            "content", "schema", "reply.schema.json")));
        return schema.RootElement.GetProperty("properties").GetProperty("recalls")
            .GetProperty("items").GetProperty("properties").GetProperty("kind").GetProperty("enum")
            .EnumerateArray().Select(kind => kind.GetString()!).ToArray();
    }

    [Fact]
    public void GeneratorKeepsTheAuthoredRecallAllowlist()
    {
        string generator = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot,
            "tools", "talk", "content.py"));
        Match list = Regex.Match(generator, @"MEMORY_KINDS\s*=\s*\[([^\]]*)\]");
        Assert.True(list.Success);
        string[] generated = Regex.Matches(list.Groups[1].Value, @"""([a-z_]+)""")
            .Select(match => match.Groups[1].Value).ToArray();
        string[] schema = SchemaKinds();
        Assert.Equal(schema, generated);
        Assert.Equal(schema.Length, schema.Distinct().Count());
    }

    [Theory]
    [InlineData("m_faith_written_accord_heard", "faith_kept_by_written_accord")]
    [InlineData("m_faith_written_accord_uneasy", "faith_kept_by_written_accord")]
    [InlineData("m_road_guide_journey", "road_directions_story_heard")]
    [InlineData("m_road_guide_well", "road_directions_story_heard")]
    public void AuthoredRecallIsAcceptedBySchema(string reply, string kind)
    {
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.RepoRoot,
            "content", "core", "replies", reply + ".json")));
        var recalls = data.RootElement.GetProperty("recalls");
        Assert.Contains(recalls.EnumerateArray(), cue => cue.GetProperty("kind").GetString() == kind);
        Assert.Contains(kind, SchemaKinds());
    }
}
