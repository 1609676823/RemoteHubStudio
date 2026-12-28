using RemoteHubStudio.Domain;

namespace RemoteHubStudio.Application;

internal enum OrderMove { ToTop, Up, Down, ToBottom }

/// <summary>Shared display order and single-row moves. / 列表展示与单行移动共用的排序规则。</summary>
internal static class WorkspaceOrder
{
    internal static IEnumerable<ConnectionProfile> Connections(IEnumerable<ConnectionProfile> profiles) =>
        profiles.OrderByDescending(profile => profile.IsFavorite)
            .ThenBy(profile => profile.SortOrder)
            .ThenBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase);

    internal static IEnumerable<ConnectionGroup> Siblings(IEnumerable<ConnectionGroup> groups) =>
        groups.OrderBy(group => group.SortOrder)
            .ThenBy(group => group.Name, StringComparer.CurrentCultureIgnoreCase);

    /// <summary>Visit each parent followed by its subtree, as in the sidebar. / 按侧栏顺序遍历父分组及其子树。</summary>
    internal static IEnumerable<(ConnectionGroup Group, int Depth, bool CanMoveUp, bool CanMoveDown)> GroupTree(
        IEnumerable<ConnectionGroup> groups)
    {
        var children = groups.GroupBy(group => group.ParentId ?? Guid.Empty)
            .ToDictionary(family => family.Key, family => Siblings(family).ToList());
        HashSet<Guid> visited = [];
        foreach (var entry in Visit(Guid.Empty, 0)) yield return entry;

        IEnumerable<(ConnectionGroup, int, bool, bool)> Visit(Guid parentId, int depth)
        {
            if (!children.TryGetValue(parentId, out var siblings)) yield break;

            for (int index = 0; index < siblings.Count; index++)
            {
                ConnectionGroup group = siblings[index];
                if (!visited.Add(group.Id)) continue;
                yield return (group, depth, index > 0, index < siblings.Count - 1);
                foreach (var child in Visit(group.Id, depth + 1)) yield return child;
            }
        }
    }

    /// <summary>Reuse existing rank slots where possible, resolving tied or extreme keys locally.
    /// / 优先复用已有排序号，遇到重号及整数边界时局部调整。</summary>
    internal static bool Move<T>(
        IEnumerable<T> orderedPeers, T selected, OrderMove move, Func<T, int> read, Action<T, int> write)
    {
        List<T> peers = orderedPeers.ToList();
        int from = peers.IndexOf(selected);
        if (from < 0) return false;
        int to = move switch
        {
            OrderMove.ToTop => 0,
            OrderMove.Up => from - 1,
            OrderMove.Down => from + 1,
            OrderMove.ToBottom => peers.Count - 1,
            _ => throw new ArgumentOutOfRangeException(nameof(move))
        };
        if (to == from || to < 0 || to >= peers.Count) return false;

        // Rotate distinct keys without drifting the user's numbering or touching unrelated rows.
        // / 区间及边界无重号时，沿用用户原来的排序号，区间外的行不变。
        int step = Math.Sign(to - from);
        if (!HasTies())
        {
            int keyToAssign = read(selected);
            for (int i = from; i != to; i += step)
            {
                T neighbor = peers[i + step];
                int oldKey = read(neighbor);
                write(neighbor, keyToAssign);
                keyToAssign = oldKey;
            }
            write(selected, keyToAssign);
            return true;
        }

        // Leave enough integer space on both sides before resolving adjacent collisions.
        // / 在两端预留足够的整数空间，再向外消解相邻的重号。
        long desired = (long)read(peers[to]) + step;
        int key = (int)Math.Clamp(desired, int.MinValue + to, int.MaxValue - (peers.Count - 1 - to));
        peers.RemoveAt(from);
        peers.Insert(to, selected);
        if (read(selected) != key) write(selected, key);

        int previous = key;
        for (int i = to - 1; i >= 0 && read(peers[i]) >= previous; i--)
        {
            write(peers[i], --previous);
        }
        int next = key;
        for (int i = to + 1; i < peers.Count && read(peers[i]) <= next; i++)
        {
            write(peers[i], ++next);
        }

        return true;

        bool HasTies()
        {
            int first = Math.Max(0, Math.Min(from, to) - 1);
            int last = Math.Min(peers.Count - 1, Math.Max(from, to) + 1);
            for (int i = first; i < last; i++)
            {
                if (read(peers[i]) == read(peers[i + 1])) return true;
            }
            return false;
        }
    }
}
