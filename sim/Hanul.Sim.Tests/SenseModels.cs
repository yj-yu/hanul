using Hanul.Sense;
using Hanul.Shared.Sense;

namespace Hanul.Sim.Tests;

/// <summary>The shipped sentence encoders, opened once for the whole test run.</summary>
internal static class SenseModels
{
    private static string Folder => Path.Combine(RepoPaths.RepoRoot, "client", "assets", "sense");

    public static readonly Lazy<SenseModel> Table = new(() => SenseModel.Load(File.ReadAllBytes(Path.Combine(Folder, "sense.bin"))));

    public static readonly Lazy<SenseTransformer> Transformer = new(() =>
        SenseTransformer.Load(File.ReadAllBytes(Path.Combine(Folder, "sense.onnx")), File.ReadAllBytes(Path.Combine(Folder, "sense.vocab")), Environment.ProcessorCount));
}
