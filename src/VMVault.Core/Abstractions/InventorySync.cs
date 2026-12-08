using VMVault.Core.Model;

namespace VMVault.Core.Abstractions;

public sealed record SyncResult(int Added, int Updated, int Missing, IReadOnlyList<Machine> Changed);

/// <summary>
/// Merges hypervisor data into stored machines. Rules:
/// - match by (hypervisor, externalId, path), then externalId alone, then config path (moved/re-registered VM);
/// - only <see cref="Machine.Detected"/>, State, ExternalId, ConfigPath and LastSeen are written;
/// - machines no longer reported are marked Missing, never deleted.
/// </summary>
public static class InventorySync
{
    public static SyncResult Merge(IList<Machine> stored, HypervisorKind kind, IReadOnlyList<DiscoveredMachine> discovered, DateTime nowUtc)
    {
        var pool = stored.Where(m => m.Hypervisor == kind).ToList();
        var matched = new HashSet<Guid>();
        var changed = new List<Machine>();
        int added = 0, updated = 0, missing = 0;

        Machine? Take(Func<Machine, bool> pred)
        {
            var m = pool.FirstOrDefault(x => !matched.Contains(x.Id) && pred(x));
            if (m != null) matched.Add(m.Id);
            return m;
        }

        // exact matches first, so a clone sharing the original's id cannot steal the original's record
        var assigned = new Machine?[discovered.Count];
        for (int i = 0; i < discovered.Count; i++)
            assigned[i] = Take(x => Eq(x.ExternalId, discovered[i].ExternalId) && PathEq(x.ConfigPath, discovered[i].ConfigPath));
        for (int i = 0; i < discovered.Count; i++)
            assigned[i] ??= Take(x => Eq(x.ExternalId, discovered[i].ExternalId))
                         ?? (discovered[i].ConfigPath is null ? null : Take(x => PathEq(x.ConfigPath, discovered[i].ConfigPath)));

        for (int i = 0; i < discovered.Count; i++)
        {
            var d = discovered[i];
            var m = assigned[i];
            if (m is null)
            {
                m = new Machine { Hypervisor = kind, CreatedUtc = nowUtc };
                stored.Add(m);
                matched.Add(m.Id);
                added++;
            }
            else updated++;

            m.ExternalId = d.ExternalId;
            m.ConfigPath = d.ConfigPath ?? m.ConfigPath;
            m.State = d.State;
            // keep previously detected IPs/snapshots when the quick listing does not provide them
            if (d.Info.IpAddresses.Count == 0) d.Info.IpAddresses = m.Detected.IpAddresses;
            if (d.Info.Snapshots.Count == 0 && m.Detected.Snapshots.Count > 0) { d.Info.Snapshots = m.Detected.Snapshots; d.Info.CurrentSnapshot ??= m.Detected.CurrentSnapshot; }
            d.Info.RefreshedUtc = nowUtc;
            m.Detected = d.Info;
            m.LastSeenUtc = nowUtc;
            changed.Add(m);
        }

        foreach (var m in pool.Where(x => !matched.Contains(x.Id) && x.State != MachineState.Missing))
        {
            m.State = MachineState.Missing;
            missing++;
            changed.Add(m);
        }
        return new SyncResult(added, updated, missing, changed);
    }

    static bool Eq(string? a, string? b) => a != null && b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    static bool PathEq(string? a, string? b)
    {
        if (a is null || b is null) return false;
        try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
        catch { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }
}
