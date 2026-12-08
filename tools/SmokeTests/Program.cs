using System.IO;
using System.Windows;
using MistShell.Models;
using MistShell.Services;
using MistShell.ViewModels;

var failures = new List<string>();
void Check(string name, Action action)
{
    try
    {
        action();
        Console.WriteLine("PASS  " + name);
    }
    catch (Exception ex)
    {
        failures.Add(name + ": " + ex.Message);
        Console.WriteLine("FAIL  " + name + " -> " + ex.Message);
    }
}

Check("DPAPI round trip", () =>
{
    const string plain = "p@ssw0rd-test-123";
    var cipher = SecretProtector.Protect(plain);
    if (cipher == plain || SecretProtector.Unprotect(cipher) != plain) throw new Exception("cipher mismatch");
});

Check("Monitor parser", () =>
{
    const string sample = """
@@UP
86400.00 12345.00
@@LOAD
0.42 0.35 0.28 2/123 4567
@@CPU
cpu  12000 100 3000 50000 1000 0 200 0 0 0
cpu  12010 100 3010 50020 1000 0 200 0 0 0
@@MEM
MemTotal: 16384000 kB
MemAvailable: 8192000 kB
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
""";
    var metrics = new SystemMonitor().Parse(sample, DateTime.UtcNow);
    if (Math.Abs(metrics.CpuPercent - 50) > 0.1) throw new Exception("CPU parse");
    if (Math.Abs(metrics.MemoryPercent - 50) > 0.1) throw new Exception("memory parse");
    if (Math.Abs(metrics.DiskPercent - 50) > 0.1) throw new Exception("disk parse");
    if (metrics.HostName != "mistshell-test") throw new Exception("host parse");
    if (metrics.TopProcesses.Count != 1) throw new Exception("process parse");
    if (metrics.TopProcesses[0].Name != "nginx: worker process") throw new Exception("process name");
    if (metrics.TopProcesses[0].MemoryBytes != 12345L * 1024) throw new Exception("process rss");
});

Check("FinalShell import", () =>
{
    var root = Path.Combine(AppContext.BaseDirectory, "mistshell-smoke-" + Guid.NewGuid().ToString("N"));
    var conn = Path.Combine(root, "conn");
    Directory.CreateDirectory(conn);
    File.WriteAllText(Path.Combine(conn, "abc_connect_config.json"),
        """{"name":"Imported","host":"10.0.0.8","port":22,"user_name":"deploy"}""");
    try
    {
        var result = FinalShellImporter.Import(root, Array.Empty<ConnectionProfile>());
        if (result.Profiles.Count != 1) throw new Exception("import count");
        if (result.Profiles[0].Host != "10.0.0.8") throw new Exception("import host");
    }
    finally
    {
        Directory.Delete(root, true);
    }
});

Check("Settings JSON", () =>
{
    var json = System.Text.Json.JsonSerializer.Serialize(new AppSettings(), JsonStore.Options);
    if (json.Contains("Infinity", StringComparison.Ordinal)) throw new Exception("infinity");
    if (!json.Contains("Mist", StringComparison.Ordinal)) throw new Exception("theme");
});

Check("MainViewModel group and privacy operations", () =>
{
    var root = Path.Combine(Path.GetTempPath(), "mistshell-vm-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    Environment.SetEnvironmentVariable("MISTSHELL_HOME", root);
    Exception? failure = null;
    var thread = new Thread(() =>
    {
        try
        {
            var app = new Application();
            var source = new[]
            {
                new ConnectionProfile { Id = "p1", Name = "生产机", Group = "生产", Host = "10.0.0.1", SortOrder = 0 },
                new ConnectionProfile { Id = "p2", Name = "测试机", Group = "测试", Host = "10.0.0.2", SortOrder = 0 }
            };
            JsonStore.Save(AppPaths.ConnectionsFile, source.ToList());
            using var vm = new MainViewModel();
            if (vm.Groups.Count != 2) throw new Exception("initial groups=" + vm.Groups.Count);
            if (!vm.TryCreateGroup("空分组", out var error)) throw new Exception(error);
            var empty = vm.Groups.Single(group => group.Name == "空分组");
            if (empty.Count != 0) throw new Exception("empty group has servers");
            var first = vm.Connections.Single(profile => profile.Name == "生产机");
            vm.MoveConnections(new[] { first }, empty, null, false);
            if (first.Group != "空分组") throw new Exception("move failed");
            if (!vm.TryRenameGroup(empty, "改名分组", out error)) throw new Exception(error);
            if (first.Group != "改名分组") throw new Exception("rename failed");
            vm.IsPrivacyMode = true;
            if (!first.DisplayName.StartsWith("服务器 ", StringComparison.Ordinal)) throw new Exception("privacy name");
            if (first.DisplayEndpoint != "***.***.***.***:****") throw new Exception("privacy endpoint");
            vm.IsPrivacyMode = false;
            vm.DeleteGroup(empty);
            if (first.Group != "默认") throw new Exception("delete group did not move server: " + first.Group);
            if (vm.Groups.Any(group => group.Name == "改名分组")) throw new Exception("group not deleted");

            var second = vm.Connections.Single(profile => profile.Name == "测试机");
            var firstSession = vm.CreateSession(first);
            var secondSession = vm.CreateSession(second);
            var thirdSession = vm.CreateSession(first);
            vm.MoveSession(firstSession, 3);
            if (vm.Sessions[0] != secondSession || vm.Sessions[1] != thirdSession || vm.Sessions[2] != firstSession)
                throw new Exception("move session to end failed");
            vm.MoveSession(firstSession, 0);
            if (vm.Sessions[0] != firstSession || vm.Sessions[1] != secondSession || vm.Sessions[2] != thirdSession)
                throw new Exception("move session to start failed");
            vm.MoveSession(thirdSession, 1);
            if (vm.Sessions[0] != firstSession || vm.Sessions[1] != thirdSession || vm.Sessions[2] != secondSession)
                throw new Exception("move session to middle failed");
            vm.MoveSession(thirdSession, 2);
            if (vm.Sessions[0] != firstSession || vm.Sessions[1] != thirdSession || vm.Sessions[2] != secondSession)
                throw new Exception("no-op move changed session order");
            vm.MoveSession(firstSession, 99);
            if (vm.Sessions[2] != firstSession) throw new Exception("out-of-range move to end failed");
            vm.MoveSession(firstSession, -5);
            if (vm.Sessions[0] != firstSession) throw new Exception("negative move to start failed");
            var straySession = vm.CreateSession(second);
            vm.RemoveSession(straySession);
            vm.MoveSession(straySession, 0);
            if (vm.Sessions.Count != 3) throw new Exception("move unknown session changed list");
            foreach (var session in vm.Sessions.ToList()) vm.RemoveSession(session);
            vm.MoveSession(thirdSession, 0);
            if (vm.Sessions.Count != 0) throw new Exception("move session on empty list changed state");
            vm.IsSidebarCollapsed = true;
            if (!vm.Settings.SidebarCollapsed) throw new Exception("sidebar collapse setting not saved");
            vm.IsSidebarCollapsed = false;
            var onlySession = vm.CreateSession(first);
            vm.MoveSession(onlySession, 10);
            if (vm.Sessions.Count != 1 || vm.Sessions[0] != onlySession)
                throw new Exception("single session move changed list");
            vm.RemoveSession(onlySession);
            app.Shutdown();
        }
        catch (Exception ex)
        {
            failure = ex;
        }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    try { Directory.Delete(root, true); } catch { }
    if (failure is not null) throw failure;
});

Console.WriteLine();
Console.WriteLine(failures.Count == 0 ? "ALL SMOKE TESTS PASSED" : $"{failures.Count} FAILURE(S)");
return failures.Count == 0 ? 0 : 1;
