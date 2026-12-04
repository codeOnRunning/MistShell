using MistShell.Models;

namespace MistShell.Services;

public sealed class GroupStore
{
    private readonly string _path;

    public GroupStore(string? path = null) => _path = path ?? AppPaths.GroupsFile;

    public List<ConnectionGroup> Load() =>
        JsonStore.Load(_path, () => new List<ConnectionGroup>());

    public void Save(IEnumerable<ConnectionGroup> groups)
    {
        var snapshot = groups
            .OrderBy(group => group.Order)
            .Select(group => group.CloneMetadata())
            .ToList();
        JsonStore.Save(_path, snapshot);
    }
}
