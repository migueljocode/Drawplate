using System;
using System.Collections.Generic;
using System.IO;

using Drawplate.Console.Ui;

using Xunit;

namespace Drawplate.Tests.Cli;

[Trait("Tier", "T0")]
public sealed class LiveProgressTests
{
    [Fact]
    public void Live_Piped_NoRedraw()
    {
        using var output = new StringWriter();
        var theme = Theme.Detect(false, new Dictionary<string, string?>(), 65001, 80);
        var live = new LiveProgress(output, theme, new TestTimeProvider());
        live.Draw(1, 1, "clip.mp4", 0.5, 1.8, TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(8));
        Assert.Equal(string.Empty, output.ToString());
    }

    [Fact]
    public void Live_Terminal_ThrottledTo10Hz()
    {
        using var output = new StringWriter();
        var theme = Theme.Detect(true, new Dictionary<string, string?> { ["TERM"] = "xterm" }, 65001, 80);
        var clock = new TestTimeProvider();
        var live = new LiveProgress(output, theme, clock);
        for (var i = 0; i < 20; i++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(50));
            live.Draw(1, 1, "clip.mp4", 0.5, 1.8, TimeSpan.FromSeconds(i), TimeSpan.FromSeconds(8));
        }

        Assert.Equal(10, Count(output.ToString(), "[1/1]"));
    }

    [Fact]
    public void Live_UnknownFraction_ShowsDashes()
    {
        using var output = new StringWriter();
        var theme = Theme.Detect(true, new Dictionary<string, string?> { ["TERM"] = "xterm" }, 437, 80);
        var live = new LiveProgress(output, theme, new TestTimeProvider());
        live.Draw(1, 1, "clip.mp4", null, null, TimeSpan.FromSeconds(12), null);
        Assert.Contains("--------------------  --%", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("eta", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Live_SubsecondEta_IsNotDisplayedAsZero()
    {
        using var output = new StringWriter();
        var theme = Theme.Detect(true, new Dictionary<string, string?> { ["TERM"] = "xterm" }, 437, 120);
        var live = new LiveProgress(output, theme, new TestTimeProvider());

        live.Draw(1, 1, "clip.mp4", 0.99, 10.0, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1));

        Assert.Contains("eta 0:01", AnsiText.Strip(output.ToString()), StringComparison.Ordinal);
    }

    [Fact]
    public void Live_NarrowTerminal_KeepsEtaVisible()
    {
        using var output = new StringWriter();
        var theme = Theme.Detect(true, new Dictionary<string, string?> { ["TERM"] = "xterm" }, 437, 32);
        var live = new LiveProgress(output, theme, new TestTimeProvider());

        live.Draw(1, 1, "clip.mp4", 0.5, 1.8, TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(8));

        Assert.Contains("eta 0:08", AnsiText.Strip(output.ToString()), StringComparison.Ordinal);
    }

    [Fact]
    public void Dashboard_NarrowTerminal_KeepsEtaVisible()
    {
        var snapshot = new RichDashboard.DashboardSnapshot(
            null,
            null,
            1,
            1,
            "clip.mp4",
            0.5,
            1.8,
            TimeSpan.FromSeconds(12),
            TimeSpan.FromSeconds(8),
            []);
        var feedOffset = 0;
        var followTail = true;

        var lines = RichDashboard.BuildDashboardBody(snapshot, 40, 4, 1.0, 0.5, false, ref feedOffset, ref followTail);

        Assert.Contains(lines, line => AnsiText.Strip(line).Contains("eta 0:08", StringComparison.Ordinal));
    }

    [Fact]
    public void Dashboard_CollapsedTerminal_UsesShortHeaderToKeepProgressPanelVisible()
    {
        var header = RichDashboard.BuildDashboardHeaderLines(80, 10, 0, utf8: false);

        Assert.Single(header);
        Assert.True(10 - header.Count - 2 >= 4);
    }

    [Fact]
    public void Dashboard_WideTerminal_ShowsEtaAndProgressBar()
    {
        var snapshot = new RichDashboard.DashboardSnapshot(
            null,
            null,
            1,
            1,
            "clip.mp4",
            0.5,
            1.8,
            TimeSpan.FromSeconds(12),
            TimeSpan.FromSeconds(8),
            []);
        var feedOffset = 0;
        var followTail = true;

        var lines = RichDashboard.BuildDashboardBody(snapshot, 100, 8, 1.0, 0.5, true, ref feedOffset, ref followTail);
        var plain = string.Join('\n', lines.ConvertAll(AnsiText.Strip));

        Assert.Contains("eta 0:08", plain, StringComparison.Ordinal);
        Assert.Contains("█", plain, StringComparison.Ordinal);
    }

    private static int Count(string value, string match)
    {
        var count = 0;
        var index = 0;
        while ((index = value.IndexOf(match, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += match.Length;
        }
        return count;
    }

    private sealed class TestTimeProvider : TimeProvider
    {
        private long _timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _timestamp;
        public void Advance(TimeSpan elapsed) => _timestamp += elapsed.Ticks;
    }
}
