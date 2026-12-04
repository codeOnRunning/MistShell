using MistShell.Infrastructure;
using MistShell.Models;

namespace MistShell.ViewModels;

public abstract class SidebarItem : ObservableObject
{
    protected SidebarItem(ConnectionGroup group) => Group = group;

    public ConnectionGroup Group { get; }
    public abstract bool IsGroupHeader { get; }
}

public sealed class SidebarGroupItem : SidebarItem
{
    private bool _isDropTarget;

    public SidebarGroupItem(ConnectionGroup group) : base(group) { }

    public override bool IsGroupHeader => true;

    public bool IsDropTarget
    {
        get => _isDropTarget;
        set => SetProperty(ref _isDropTarget, value);
    }
}

public sealed class SidebarConnectionItem : SidebarItem
{
    private bool _isDropBefore;
    private bool _isDropAfter;

    public SidebarConnectionItem(ConnectionGroup group, ConnectionProfile profile) : base(group)
        => Profile = profile;

    public override bool IsGroupHeader => false;

    public ConnectionProfile Profile { get; }

    public bool IsDropBefore
    {
        get => _isDropBefore;
        set => SetProperty(ref _isDropBefore, value);
    }

    public bool IsDropAfter
    {
        get => _isDropAfter;
        set => SetProperty(ref _isDropAfter, value);
    }
}
