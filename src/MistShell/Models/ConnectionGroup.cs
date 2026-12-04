using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using MistShell.Infrastructure;
using MistShell.Services;

namespace MistShell.Models;

/// <summary>
/// A user-managed server group. Groups are stored independently from
/// connections so that an empty group can survive restarts.
/// </summary>
public sealed class ConnectionGroup : ObservableObject
{
    private string _name = "";
    private int _order;
    private bool _isExpanded = true;
    private string _privacyAlias = "分组";

    public string Name
    {
        get => _name;
        set
        {
            if (!SetProperty(ref _name, value)) return;
            OnPropertiesChanged(nameof(DisplayName));
        }
    }

    public int Order
    {
        get => _order;
        set => SetProperty(ref _order, value);
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    [JsonIgnore]
    public ObservableCollection<ConnectionProfile> Connections { get; } = new();

    [JsonIgnore]
    public int Count => Connections.Count;

    [JsonIgnore]
    public string CountText => Count.ToString();

    [JsonIgnore]
    public string PrivacyAlias
    {
        get => _privacyAlias;
        set
        {
            if (!SetProperty(ref _privacyAlias, value)) return;
            OnPropertiesChanged(nameof(DisplayName));
        }
    }

    [JsonIgnore]
    public string DisplayName => PrivacyMode.IsEnabled ? PrivacyAlias : Name;

    public void SetConnections(IReadOnlyList<ConnectionProfile> items)
    {
        if (Connections.Count == items.Count)
        {
            var unchanged = true;
            for (var i = 0; i < items.Count; i++)
            {
                if (!ReferenceEquals(Connections[i], items[i]))
                {
                    unchanged = false;
                    break;
                }
            }
            if (unchanged) return;
        }

        Connections.Clear();
        foreach (var item in items) Connections.Add(item);
        OnPropertiesChanged(nameof(Count), nameof(CountText));
    }

    public void RaisePrivacyDisplayChanged() => OnPropertiesChanged(nameof(DisplayName));

    public ConnectionGroup CloneMetadata() => new()
    {
        Name = Name,
        Order = Order,
        IsExpanded = IsExpanded
    };
}
