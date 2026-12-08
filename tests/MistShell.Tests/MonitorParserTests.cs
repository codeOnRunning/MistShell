using MistShell.Services;

namespace MistShell.Tests;

public class MonitorParserTests
{
    private const string Fixture = """
@@UP
86400.00 12345.00
@@LOAD
0.42 0.35 0.28 2/123 4567
@@CPU
cpu  12000 100 3000 50000 1000 0 200 0 0 0
cpu  12010 100 3010 50020 1000 0 200 0 0 0
@@MEM
MemTotal: 16384000 kB
MemFree: 4096000 kB
MemAvailable: 8192000 kB
Buffers: 200000 kB
Cached: 2000000 kB
SwapTotal: 2097152 kB
SwapFree: 1048576 kB
@@DISK
/dev/sda1 104857600 52428800 52428800 50% /
@@NET
  eth0: 1000000 1000 0 0 0 0 0 0 500000 900 0 0 0 0 0 0
@@HOST
mistshell-test
@@TOP
  821 4.2 1.1 12345 nginx: worker process
  921 2.1 3.4 2048 node
""";

    [Fact]
    public void ParsesSystemMetrics()
    {
        var metrics = new SystemMonitor().Parse(Fixture, DateTime.UtcNow);
        Assert.Equal(50, metrics.CpuPercent, 0);
        Assert.Equal(50, metrics.MemoryPercent, 0.01);
        Assert.Equal(50, metrics.DiskPercent, 0.01);
        Assert.Equal(50, metrics.SwapPercent, 0.01);
        Assert.Equal("mistshell-test", metrics.HostName);
        Assert.Equal(TimeSpan.FromHours(24), metrics.Uptime);
        Assert.Equal(2, metrics.TopProcesses.Count);
        Assert.Equal("nginx: worker process", metrics.TopProcesses[0].Name);
        Assert.Equal(12345L * 1024, metrics.TopProcesses[0].MemoryBytes);
    }

    [Fact]
    public void HandlesEmptyOutputWithoutThrowing()
    {
        var metrics = new SystemMonitor().Parse("", DateTime.UtcNow);
        Assert.Equal(0, metrics.CpuPercent);
        Assert.Empty(metrics.TopProcesses);
    }

    [Fact]
    public void MonitorViewModelAppliesTopCountAndMemoryDisplayMode()
    {
        var metrics = new SystemMonitor().Parse(Fixture, DateTime.UtcNow);
        for (var i = 0; i < 5; i++)
        {
            metrics.TopProcesses.Add(new Models.ProcessMetric
            {
                Pid = 1000 + i,
                Name = "worker-" + i,
                CpuPercent = 1,
                MemoryPercent = 0.5,
                MemoryBytes = 1024 * 1024
            });
        }

        using var viewModel = new MistShell.ViewModels.MonitorViewModel();
        viewModel.Apply(metrics);

        Assert.Equal(7, viewModel.TopProcesses.Count);
        Assert.Equal("进程占用 Top 10", viewModel.TopProcessTitle);

        viewModel.TopProcessCount = 5;
        Assert.Equal(5, viewModel.TopProcesses.Count);
        Assert.Equal("进程占用 Top 5", viewModel.TopProcessTitle);

        viewModel.MemoryAsPercent = false;
        Assert.DoesNotContain("%", viewModel.MemoryText);
        Assert.Contains("GB", viewModel.MemoryDetail);
        Assert.Equal("12.1 MB", viewModel.TopProcesses[0].MemoryText);
    }

    [Fact]
    public void CalculatesProcessCpuFromTickDelta()
    {
        const string first = """
        @@CLK
        100
        @@PSTAT
        1000 (nginx) S 1 2 3 4 5 6 7 8 9 10 100 50 0 0
        @@TOP
        1000 1.0 2.0 1024 nginx
        """;
        const string second = """
        @@CLK
        100
        @@PSTAT
        1000 (nginx) S 1 2 3 4 5 6 7 8 9 10 150 80 0 0
        @@TOP
        1000 1.0 2.0 1024 nginx
        """;
        var monitor = new SystemMonitor();
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var firstMetrics = monitor.Parse(first, start);
        var secondMetrics = monitor.Parse(second, start.AddSeconds(1));

        Assert.Single(firstMetrics.TopProcesses);
        Assert.Equal(1.0, firstMetrics.TopProcesses[0].CpuPercent, 1);
        Assert.Equal(80.0, secondMetrics.TopProcesses[0].CpuPercent, 1);
    }
}
