using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Threading;
using MistShell.Infrastructure;
using MistShell.Models;
using MistShell.Services;

namespace MistShell.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly ProfileStore _profileStore = new();
    private readonly GroupStore _groupStore = new();
    private readonly SettingsStore _settingsStore = new();
    private readonly DispatcherTimer _memoryTimer;
    private ConnectionProfile? _selectedConnection;
    private SessionViewModel? _selectedSession;
    private string _searchText = "";
    private string _statusText = "就绪";
    private string _memoryText = "内存 —";
    private string _quickCommand = "";
    private bool _isDockOpen;
    private bool _isSidebarCollapsed;
    private int _dockIndex;
    private string _themeDisplayName = "雾纸";
    private bool _isBusy;
    private int _historyIndex = -1;
    private bool _isPrivacyMode;
    private bool _suppressSidebarRefresh;
    private int _disposed;

    public MainViewModel()
    {
        Settings = _settingsStore.Load();
        if (Settings.Snippets.Count == 0) Settings.Snippets = AppSettings.CreateDefaultSnippets();
        Connections = new ObservableCollection<ConnectionProfile>(_profileStore.Load());
        foreach (var profile in Connections) Watch(profile);

        Groups = new ObservableCollection<ConnectionGroup>();
        SidebarItems = new ObservableCollection<SidebarItem>();
        InitializeGroups();
        RebuildSidebar();

        Connections.CollectionChanged += (_, _) =>
        {
            OnPropertiesChanged(nameof(HasConnections), nameof(ConnectionCountText));
            if (!_suppressSidebarRefresh) RebuildSidebar();
        };
        Sessions.CollectionChanged += (_, _) =>
        {
            OnPropertiesChanged(nameof(HasSessions), nameof(SessionCountText));
            if (Sessions.Count == 0) SelectedSession = null;
        };

        _isDockOpen = Settings.DockOpen;
        _isSidebarCollapsed = Settings.SidebarCollapsed;
        _dockIndex = Math.Clamp(Settings.DockTab, 0, 2);
        _themeDisplayName = DisplayTheme(Settings.Theme);
        ThemeManager.Apply(ThemeManager.Resolve(Settings.Theme));

        Snippets = new ObservableCollection<CommandSnippet>(Settings.Snippets);
        PrivacyMode.Changed += OnPrivacyModeChanged;
        _memoryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _memoryTimer.Tick += (_, _) => UpdateMemory();
        _memoryTimer.Start();
        UpdateMemory();
    }

    public AppSettings Settings { get; }
    public ObservableCollection<ConnectionProfile> Connections { get; }
    public ObservableCollection<ConnectionGroup> Groups { get; }
    public ObservableCollection<SidebarItem> SidebarItems { get; }
    public ObservableCollection<SessionViewModel> Sessions { get; } = new();
    public ObservableCollection<CommandSnippet> Snippets { get; }

    public Func<HostKeyInfo, HostKeyDecision>? HostKeyVerifier { get; set; }

    public ConnectionProfile? SelectedConnection
    {
        get => _selectedConnection;
        set => SetProperty(ref _selectedConnection, value);
    }

    public SessionViewModel? SelectedSession
    {
        get => _selectedSession;
        set
        {
            if (!SetProperty(ref _selectedSession, value)) return;
            OnPropertiesChanged(nameof(HasSelectedSession), nameof(SelectedSessionTitle), nameof(SelectedSessionHost));
            ActiveSessionChanged?.Invoke(value);
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value)) return;
            RebuildSidebar();
        }
    }

    public bool IsPrivacyMode
    {
        get => _isPrivacyMode;
        set
        {
            if (!SetProperty(ref _isPrivacyMode, value)) return;
            PrivacyMode.Set(value);
        }
    }

    public void TogglePrivacyMode() => IsPrivacyMode = !IsPrivacyMode;

    public string StatusText { get => _statusText; set => SetProperty(ref _statusText, value); }
    public string MemoryText { get => _memoryText; set => SetProperty(ref _memoryText, value); }
    public string QuickCommand { get => _quickCommand; set => SetProperty(ref _quickCommand, value); }
    public string ThemeDisplayName { get => _themeDisplayName; set => SetProperty(ref _themeDisplayName, value); }
    public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }

    public bool IsDockOpen
    {
        get => _isDockOpen;
        set
        {
            if (!SetProperty(ref _isDockOpen, value)) return;
            Settings.DockOpen = value;
            SaveSettings();
        }
    }

    public bool IsSidebarCollapsed
    {
        get => _isSidebarCollapsed;
        set
        {
            if (!SetProperty(ref _isSidebarCollapsed, value)) return;
            Settings.SidebarCollapsed = value;
            SaveSettings();
        }
    }

    public int DockIndex
    {
        get => _dockIndex;
        set
        {
            if (!SetProperty(ref _dockIndex, value)) return;
            Settings.DockTab = value;
            SaveSettings();
            DockTabChanged?.Invoke(value);
        }
    }

    public bool HasConnections => Connections.Count > 0;
    public bool HasSessions => Sessions.Count > 0;
    public bool HasSelectedSession => SelectedSession is not null;
    public string ConnectionCountText =>
        $"{Connections.Count} 台服务器" + (IsPrivacyMode ? " · 打码中" : "");
    public string SessionCountText => Sessions.Count == 0 ? "无活动会话" : $"{Sessions.Count} 个会话";
    public string SelectedSessionTitle => SelectedSession?.DisplayTitle ?? "未选择会话";
    public string SelectedSessionHost => SelectedSession?.DisplayHost ?? "从左侧选择服务器开始";

    public string AppVersion
    {
        get
        {
            var version = typeof(MainViewModel).Assembly.GetName().Version;
            return version is null ? "v0.0.0" : $"v{version.ToString(3)}";
        }
    }

    public event Action<SessionViewModel?>? ActiveSessionChanged;
    public event Action<int>? DockTabChanged;
    public event Action? ThemeChanged;

    private void InitializeGroups()
    {
        _suppressSidebarRefresh = true;
        try
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var loaded = _groupStore.Load()
                .OrderBy(group => group.Order)
                .ThenBy(group => group.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var group in loaded)
            {
                var name = group.Name?.Trim() ?? "";
                if (name.Length == 0 || !names.Add(name)) continue;
                group.Name = name;
                group.Order = Groups.Count;
                Groups.Add(group);
                WatchGroup(group);
            }

            foreach (var profile in Connections)
            {
                var name = NormalizeGroupName(profile.Group);
                profile.Group = name;
                if (!names.Add(name)) continue;
                var group = new ConnectionGroup { Name = name, Order = Groups.Count };
                Groups.Add(group);
                WatchGroup(group);
            }

            if (Groups.Count == 0)
            {
                var fallback = new ConnectionGroup { Name = "默认", Order = 0 };
                Groups.Add(fallback);
                WatchGroup(fallback);
            }

            NormalizeGroupOrders();
            NormalizeSortOrders();
            SaveGroups();
        }
        finally
        {
            _suppressSidebarRefresh = false;
        }
    }

    private void WatchGroup(ConnectionGroup group)
    {
        group.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ConnectionGroup.IsExpanded))
            {
                SaveGroups();
                if (!_suppressSidebarRefresh) RebuildSidebar();
            }
        };
    }

    private void Watch(ConnectionProfile profile)
    {
        profile.PropertyChanged += (_, args) =>
        {
            if (_suppressSidebarRefresh) return;
            if (args.PropertyName is nameof(ConnectionProfile.Name)
                or nameof(ConnectionProfile.Group)
                or nameof(ConnectionProfile.Host))
            {
                if (args.PropertyName == nameof(ConnectionProfile.Group))
                    EnsureGroupsForConnections();
                RebuildSidebar();
            }
        };
    }

    private static string NormalizeGroupName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? "默认" : name.Trim();

    private static bool GroupEquals(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private ConnectionGroup GetOrCreateGroup(string name)
    {
        var normalized = NormalizeGroupName(name);
        var group = Groups.FirstOrDefault(candidate => GroupEquals(candidate.Name, normalized));
        if (group is not null) return group;
        group = new ConnectionGroup { Name = normalized, Order = Groups.Count };
        Groups.Add(group);
        WatchGroup(group);
        return group;
    }

    private void EnsureGroupsForConnections()
    {
        var previousState = _suppressSidebarRefresh;
        _suppressSidebarRefresh = true;
        try
        {
            var names = new HashSet<string>(
                Groups.Select(group => group.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var profile in Connections)
            {
                var name = NormalizeGroupName(profile.Group);
                if (profile.Group != name) profile.Group = name;
                if (!names.Add(name)) continue;
                var group = new ConnectionGroup { Name = name, Order = Groups.Count };
                Groups.Add(group);
                WatchGroup(group);
            }
        }
        finally
        {
            _suppressSidebarRefresh = previousState;
        }
    }

    private void NormalizeGroupOrders()
    {
        var ordered = Groups
            .OrderBy(group => group.Order)
            .ThenBy(group => group.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        for (var i = 0; i < ordered.Count; i++) ordered[i].Order = i;
        ReorderGroupsCollection(ordered);
    }

    private void ReorderGroupsCollection(IReadOnlyList<ConnectionGroup> ordered)
    {
        Groups.Clear();
        foreach (var group in ordered) Groups.Add(group);
    }

    private void NormalizeSortOrders()
    {
        var hasStoredOrder = Connections.Any(profile => profile.SortOrder >= 0);
        foreach (var group in Groups)
        {
            var list = Connections
                .Where(profile => GroupEquals(profile.Group, group.Name))
                .ToList();
            list = hasStoredOrder
                ? list.OrderBy(profile => profile.SortOrder < 0 ? int.MaxValue : profile.SortOrder)
                    .ThenBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList()
                : list.OrderByDescending(profile => profile.IsFavorite)
                    .ThenBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            for (var i = 0; i < list.Count; i++) list[i].SortOrder = i;
        }
    }

    private void SyncGroupCollections()
    {
        foreach (var group in Groups)
        {
            var list = Connections
                .Where(profile => GroupEquals(profile.Group, group.Name))
                .OrderBy(profile => profile.SortOrder)
                .ThenBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            group.SetConnections(list);
        }
    }

    public void RebuildSidebar()
    {
        if (_suppressSidebarRefresh) return;
        EnsureGroupsForConnections();
        SyncGroupCollections();

        var orderedGroups = Groups.OrderBy(group => group.Order).ToList();
        var groupIndex = 0;
        foreach (var group in orderedGroups)
            group.PrivacyAlias = $"分组 {++groupIndex}";

        var serverIndex = 0;
        foreach (var group in orderedGroups)
        foreach (var profile in group.Connections)
            profile.PrivacyAlias = $"服务器 {++serverIndex}";

        var query = SearchText.Trim();
        var items = new List<SidebarItem>();
        foreach (var group in orderedGroups)
        {
            var groupMatches = query.Length > 0 &&
                               group.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
            var matches = group.Connections
                .Where(profile => query.Length == 0 || groupMatches || profile.Matches(query))
                .ToList();
            if (query.Length > 0 && matches.Count == 0) continue;

            items.Add(new SidebarGroupItem(group));
            if (!group.IsExpanded && query.Length == 0) continue;
            items.AddRange(matches.Select(profile => new SidebarConnectionItem(group, profile)));
        }

        SidebarItems.Clear();
        foreach (var item in items) SidebarItems.Add(item);
    }

    public bool TryCreateGroup(string rawName, out string error)
    {
        var name = rawName.Trim();
        if (name.Length == 0)
        {
            error = "分组名称不能为空。";
            return false;
        }
        if (name.Length > 40)
        {
            error = "分组名称不能超过 40 个字符。";
            return false;
        }
        if (Groups.Any(group => GroupEquals(group.Name, name)))
        {
            error = "已存在同名分组。";
            return false;
        }

        var newGroup = new ConnectionGroup { Name = name, Order = Groups.Count };
        Groups.Add(newGroup);
        WatchGroup(newGroup);
        SaveGroups();
        RebuildSidebar();
        error = "";
        return true;
    }

    public bool TryRenameGroup(ConnectionGroup group, string rawName, out string error)
    {
        var name = rawName.Trim();
        if (name.Length == 0)
        {
            error = "分组名称不能为空。";
            return false;
        }
        if (name.Length > 40)
        {
            error = "分组名称不能超过 40 个字符。";
            return false;
        }
        if (!Groups.Contains(group))
        {
            error = "分组不存在。";
            return false;
        }
        if (GroupEquals(group.Name, name))
        {
            error = "";
            return true;
        }
        if (Groups.Any(candidate => !ReferenceEquals(candidate, group) && GroupEquals(candidate.Name, name)))
        {
            error = "已存在同名分组。";
            return false;
        }

        var oldName = group.Name;
        _suppressSidebarRefresh = true;
        try
        {
            foreach (var profile in Connections.Where(profile => GroupEquals(profile.Group, oldName)))
                profile.Group = name;
            group.Name = name;
        }
        finally
        {
            _suppressSidebarRefresh = false;
        }

        SaveGroups();
        _ = SaveConnectionsAsync();
        RebuildSidebar();
        error = "";
        return true;
    }

    public void DeleteGroup(ConnectionGroup group)
    {
        if (!Groups.Contains(group)) return;

        var targetName = GroupEquals(group.Name, "默认") ? "未分组" : "默认";
        var moving = Connections.Where(profile => GroupEquals(profile.Group, group.Name)).ToList();
        ConnectionGroup? target = null;
        if (moving.Count > 0)
        {
            target = Groups.FirstOrDefault(candidate => !ReferenceEquals(candidate, group) &&
                                                       GroupEquals(candidate.Name, targetName));
            if (target is null)
            {
                target = new ConnectionGroup { Name = targetName, Order = Groups.Count };
                Groups.Add(target);
                WatchGroup(target);
            }
        }

        _suppressSidebarRefresh = true;
        try
        {
            if (target is not null)
            {
                var nextSortOrder = Connections
                    .Where(profile => GroupEquals(profile.Group, target.Name))
                    .Select(profile => profile.SortOrder)
                    .DefaultIfEmpty(-1)
                    .Max() + 1;
                foreach (var profile in moving)
                {
                    profile.Group = target.Name;
                    profile.SortOrder = nextSortOrder++;
                }
            }
            Groups.Remove(group);
        }
        finally
        {
            _suppressSidebarRefresh = false;
        }

        if (Groups.Count == 0)
        {
            var fallback = new ConnectionGroup { Name = "默认", Order = 0 };
            Groups.Add(fallback);
            WatchGroup(fallback);
        }

        NormalizeGroupOrders();
        NormalizeSortOrders();
        SaveGroups();
        _ = SaveConnectionsAsync();
        RebuildSidebar();
    }

    /// <summary>Moves servers into a target group at a specific position.</summary>
    public void MoveConnections(
        IEnumerable<ConnectionProfile> profiles,
        ConnectionGroup targetGroup,
        ConnectionProfile? insertBefore,
        bool insertAfter)
    {
        if (!Groups.Contains(targetGroup)) return;
        var moved = profiles.Distinct().ToList();
        if (moved.Count == 0) return;

        _suppressSidebarRefresh = true;
        try
        {
            var targetList = Connections
                .Where(profile => GroupEquals(profile.Group, targetGroup.Name) &&
                                  !moved.Contains(profile))
                .OrderBy(profile => profile.SortOrder)
                .ToList();

            var index = targetList.Count;
            if (insertBefore is not null)
            {
                var targetIndex = targetList.IndexOf(insertBefore);
                if (targetIndex >= 0) index = insertAfter ? targetIndex + 1 : targetIndex;
            }

            foreach (var profile in moved) profile.Group = targetGroup.Name;
            var final = new List<ConnectionProfile>(targetList);
            final.InsertRange(Math.Clamp(index, 0, final.Count), moved);
            for (var i = 0; i < final.Count; i++) final[i].SortOrder = i;

            foreach (var group in Groups.Where(candidate => !ReferenceEquals(candidate, targetGroup)))
            {
                var list = Connections
                    .Where(profile => GroupEquals(profile.Group, group.Name))
                    .OrderBy(profile => profile.SortOrder)
                    .ThenBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                for (var i = 0; i < list.Count; i++) list[i].SortOrder = i;
            }
        }
        finally
        {
            _suppressSidebarRefresh = false;
        }

        targetGroup.IsExpanded = true;
        SaveGroups();
        _ = SaveConnectionsAsync();
        RebuildSidebar();
    }

    /// <summary>Moves a group before/after another group in the sidebar.</summary>
    public void MoveGroup(ConnectionGroup group, ConnectionGroup? target, bool insertAfter)
    {
        if (target is null || ReferenceEquals(group, target) || !Groups.Contains(group) || !Groups.Contains(target))
            return;

        var ordered = Groups.OrderBy(candidate => candidate.Order).ToList();
        ordered.Remove(group);
        var index = ordered.IndexOf(target);
        if (index < 0) return;
        if (insertAfter) index++;
        ordered.Insert(Math.Clamp(index, 0, ordered.Count), group);
        for (var i = 0; i < ordered.Count; i++) ordered[i].Order = i;
        ReorderGroupsCollection(ordered);
        SaveGroups();
        RebuildSidebar();
    }

    public SessionViewModel CreateSession(ConnectionProfile profile)
    {
        var (password, passphrase) = SettingsStore.ResolveCredentials(profile);
        var baseTitle = profile.Name;
        var title = baseTitle;
        var suffix = 2;
        var usedTitles = Sessions.Select(s => s.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        while (usedTitles.Contains(title)) title = $"{baseTitle} ({suffix++})";

        var session = new SessionViewModel(
            profile,
            password,
            passphrase,
            Settings,
            info => HostKeyVerifier?.Invoke(info) ?? HostKeyDecision.Reject,
            keyType => GetKnownHostKey(profile, keyType),
            title,
            SettingsStore.ResolvePrivateKeyContent(Settings, profile));
        session.DataReceived += (s, data) => DataReceived?.Invoke(s, data);
        session.Disconnected += (s, reason) => SessionDisconnected?.Invoke(s, reason);
        Sessions.Add(session);
        SelectedSession = session;
        SelectedConnection = profile;
        StatusText = $"正在连接 {profile.DisplayName}…";
        return session;
    }

    public event Action<SessionViewModel, byte[]>? DataReceived;
    public event Action<SessionViewModel, string>? SessionDisconnected;

    /// <summary>
    /// Moves a session tab to <paramref name="insertIndex"/>, where the index is the position
    /// in the current list before which the tab should be inserted (0..Count).
    /// </summary>
    public void MoveSession(SessionViewModel session, int insertIndex)
    {
        var oldIndex = Sessions.IndexOf(session);
        if (oldIndex < 0) return;
        if (insertIndex > oldIndex) insertIndex--;
        insertIndex = Math.Clamp(insertIndex, 0, Sessions.Count - 1);
        if (insertIndex == oldIndex) return;
        Sessions.Move(oldIndex, insertIndex);
        SelectedSession = session;
    }

    public void RemoveSession(SessionViewModel session)
    {
        session.Dispose();
        var index = Sessions.IndexOf(session);
        if (index < 0) return;
        Sessions.Remove(session);
        if (SelectedSession == session)
            SelectedSession = Sessions.Count == 0 ? null : Sessions[Math.Clamp(index, 0, Sessions.Count - 1)];
        if (Sessions.Count == 0) StatusText = "就绪";
    }

    public void AddConnection(ConnectionProfile profile)
    {
        var existing = Connections.FirstOrDefault(connection => connection.Id == profile.Id);
        if (existing is null)
        {
            var group = GetOrCreateGroup(profile.Group);
            profile.Group = group.Name;
            profile.SortOrder = Connections.Count(connection => GroupEquals(connection.Group, group.Name));
            Connections.Add(profile);
            Watch(profile);
        }
        else
        {
            var groupChanged = !GroupEquals(existing.Group, profile.Group);
            existing.Name = profile.Name;
            existing.Group = profile.Group;
            existing.Host = profile.Host;
            existing.Port = profile.Port;
            existing.Username = profile.Username;
            existing.AuthMethod = profile.AuthMethod;
            existing.EncryptedPassword = profile.EncryptedPassword;
            existing.PrivateKeyPath = profile.PrivateKeyPath;
            existing.PrivateKeyId = profile.PrivateKeyId;
            existing.EncryptedPassphrase = profile.EncryptedPassphrase;
            existing.Color = profile.Color;
            existing.Notes = profile.Notes;
            existing.UpdatedUtc = DateTimeOffset.UtcNow;
            if (groupChanged)
            {
                var group = GetOrCreateGroup(profile.Group);
                existing.Group = group.Name;
                existing.SortOrder = Connections.Count(connection => GroupEquals(connection.Group, group.Name));
            }
        }

        SaveGroups();
        _ = SaveConnectionsAsync();
        RebuildSidebar();
        OnPropertiesChanged(nameof(HasConnections), nameof(ConnectionCountText));
    }

    public void RemoveConnection(ConnectionProfile profile)
    {
        Connections.Remove(profile);
        NormalizeSortOrders();
        SaveGroups();
        _ = SaveConnectionsAsync();
        RebuildSidebar();
        OnPropertiesChanged(nameof(HasConnections), nameof(ConnectionCountText));
    }

    public async Task SaveConnectionsAsync()
    {
        try { await _profileStore.SaveAsync(Connections); }
        catch (Exception ex) { AppLog.Write("Saving connections failed.", ex); }
    }

    public string? GetKnownHostKey(ConnectionProfile profile, string? keyType = null)
    {
        if (!string.IsNullOrWhiteSpace(keyType) &&
            Settings.KnownHostKeyTypes.TryGetValue($"{profile.Host}:{profile.Port}|{keyType}", out var typed))
            return typed;
        return Settings.KnownHostKeys.TryGetValue($"{profile.Host}:{profile.Port}", out var value) ? value : null;
    }

    public void SaveKnownHostKey(HostKeyInfo info)
    {
        Settings.KnownHostKeys[$"{info.Host}:{info.Port}"] = info.Fingerprint;
        Settings.KnownHostKeyTypes[$"{info.Host}:{info.Port}|{info.KeyType}"] = info.Fingerprint;
        SaveSettings();
    }

    public void SetTheme(string key)
    {
        Settings.Theme = key;
        var palette = ThemeManager.Resolve(key);
        ThemeManager.Apply(palette);
        ThemeDisplayName = DisplayTheme(key);
        SaveSettings();
        ThemeChanged?.Invoke();
    }

    public void ToggleLightDark()
    {
        var current = ThemeManager.Current.Key;
        var index = ThemePalettes.All.ToList().FindIndex(theme => theme.Key == current);
        var next = ThemePalettes.All[(Math.Max(index, -1) + 1) % ThemePalettes.All.Count];
        SetTheme(next.Key);
    }

    public static string DisplayTheme(string key) => key switch
    {
        "Sand" => "暖砂",
        "Sakura" => "樱雾",
        "Glacier" => "冰川",
        "Sage" => "青苔",
        "Slate" => "深岩",
        "Midnight" => "午夜蓝",
        "Ember" => "炭火",
        "Amethyst" => "紫夜",
        "Carbon" => "石墨",
        "System" => "跟随系统",
        _ => "雾纸"
    };

    public void SetStatus(string text) => StatusText = text;

    public void RecordCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        Settings.CommandHistory.RemoveAll(c => string.Equals(c, command, StringComparison.Ordinal));
        Settings.CommandHistory.Insert(0, command);
        if (Settings.CommandHistory.Count > 200) Settings.CommandHistory.RemoveRange(200, Settings.CommandHistory.Count - 200);
        _historyIndex = -1;
        SaveSettings();
    }

    public string? GetPreviousCommand()
    {
        if (Settings.CommandHistory.Count == 0) return null;
        _historyIndex = Math.Min(Settings.CommandHistory.Count - 1, _historyIndex + 1);
        return Settings.CommandHistory[_historyIndex];
    }

    public string? GetNextCommand()
    {
        if (Settings.CommandHistory.Count == 0) return null;
        _historyIndex = Math.Max(-1, _historyIndex - 1);
        return _historyIndex < 0 ? "" : Settings.CommandHistory[_historyIndex];
    }

    public void AddSnippet(string name, string command)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(command)) return;
        var snippet = new CommandSnippet { Name = name.Trim(), Command = command.Trim(), Group = "自定义" };
        Settings.Snippets.Add(snippet);
        Snippets.Add(snippet);
        SaveSettings();
    }

    public void RemoveSnippet(CommandSnippet snippet)
    {
        Settings.Snippets.Remove(snippet);
        Snippets.Remove(snippet);
        SaveSettings();
    }

    public void SaveSettings()
    {
        try { _settingsStore.Save(Settings); }
        catch (Exception ex) { AppLog.Write("Saving settings failed.", ex); }
    }

    private void SaveGroups()
    {
        try { _groupStore.Save(Groups); }
        catch (Exception ex) { AppLog.Write("Saving groups failed.", ex); }
    }

    private void OnPrivacyModeChanged()
    {
        foreach (var profile in Connections) profile.RaisePrivacyDisplayChanged();
        foreach (var group in Groups) group.RaisePrivacyDisplayChanged();
        foreach (var session in Sessions)
        {
            session.RaisePrivacyDisplayChanged();
            session.Monitor.RaisePrivacyDisplayChanged();
        }
        OnPropertiesChanged(nameof(ConnectionCountText), nameof(SelectedSessionTitle), nameof(SelectedSessionHost));

        if (SelectedSession is { } active)
        {
            if (StatusText.StartsWith("已连接 ", StringComparison.Ordinal))
                StatusText = $"已连接 {active.DisplayTitle}";
            else if (StatusText.StartsWith("正在连接 ", StringComparison.Ordinal))
                StatusText = $"正在连接 {active.DisplayTitle}…";
        }

        RebuildSidebar();
    }

    private void UpdateMemory()
    {
        var bytes = MemoryMeter.GetProcessTreeWorkingSet();
        MemoryText = $"占用 {bytes / 1024d / 1024d:0} MB";
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        _memoryTimer.Stop();
        PrivacyMode.Changed -= OnPrivacyModeChanged;
        foreach (var session in Sessions.ToList()) session.Dispose();
        SaveGroups();
        SaveSettings();
    }
}
