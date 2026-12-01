using System.Globalization;
using Hanul.Server.Headless;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Server.Tests;

public sealed class HeadlessSiegeMatrixTests
{
    [Fact]
    public void ParallelAndSerialRunsWriteTheSameRowsInSeedOrder()
    {
        ContentDatabase content = ContentDatabase.LoadDirectory(RepoPaths.ContentRoot);
        string[] parameters =
        [
            "--siege-matrix", "2", "--seed", "42", "--terrain", "forest", "--weather", "rain",
            "--siege-kit", "1,1,2", "--headless-ticks", "10",
        ];
        using var parallel = new StringWriter(CultureInfo.InvariantCulture);
        using var serial = new StringWriter(CultureInfo.InvariantCulture);
        HeadlessSiegeMatrix.Run(content, ServerOptions.Parse(parameters), parallel);
        HeadlessSiegeMatrix.Run(content, ServerOptions.Parse([.. parameters, "--serial-battles"]), serial);

        Assert.Equal(parallel.ToString(), serial.ToString());
        string[] lines = parallel.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("seed,terrain,weather", lines[0]);
        Assert.StartsWith("42,Forest,Rain,1,1,2,10,ongoing,", lines[1]);
        Assert.StartsWith("43,Forest,Rain,1,1,2,10,ongoing,", lines[2]);
        Assert.All(lines.Skip(1), line => Assert.Equal(lines[0].Split(',').Length, line.Split(',').Length));
    }

    [Fact]
    public void MatrixRejectsOverlappingModesAndOverflowingSeedRanges()
    {
        Assert.ThrowsAny<ArgumentException>(() => ServerOptions.Parse(["--siege-matrix", "0"]));
        Assert.ThrowsAny<ArgumentException>(() => ServerOptions.Parse(["--siege-matrix", "2", "--headless-days", "3"]));
        Assert.ThrowsAny<ArgumentException>(() => ServerOptions.Parse(["--siege-matrix", "2", "--trace-seconds", "1"]));
        Assert.ThrowsAny<ArgumentException>(() => ServerOptions.Parse(["--siege-matrix", "2", "--seed", ulong.MaxValue.ToString(CultureInfo.InvariantCulture)]));
        Assert.ThrowsAny<ArgumentException>(() => ServerOptions.Parse(["--siege-kit", "1,2"]));
    }
}
