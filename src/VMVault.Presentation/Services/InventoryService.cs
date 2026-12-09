using System.IO;
using VMVault.Core.Abstractions;
using VMVault.Core.Model;

namespace VMVault.Presentation.Services;

public sealed class InventoryService(IEnumerable<IHypervisorProvider> providers, VaultService vault, SettingsService settings)
{
    public IReadOnlyList<IHypervisorProvider> Providers { get; } = providers.ToList();
    /// <summary>Providers whose module is switched on in Configuración (all of them by default).</summary>
    public IEnumerable<IHypervisorProvider> Enabled => Providers.Where(p => IsEnabled(p.Kind));
    public bool IsEnabled(HypervisorKind kind) => !settings.Current.DisabledHypervisors.Contains(kind.ToString());
    public Dictionary<HypervisorKind, HypervisorStatus> Status { get; } = new();

    public IHypervisorProvider? For(HypervisorKind kind) => Providers.FirstOrDefault(p => p.Kind == kind);

    public async Task DetectAsync(CancellationToken ct = default)
    {
        foreach (var p in Enabled)
        {
            try { Status[p.Kind] = await p.DetectAsync(ct); }
            catch (HypervisorException ex) { Status[p.Kind] = new(false, null, null, ex.Message); }
        }
    }

    /// <summary>Lists every installed hypervisor and merges into the vault. Never deletes records.</summary>
    public async Task<string> RefreshAllAsync(CancellationToken ct = default)
    {
        await DetectAsync(ct);
        var summary = new List<string>();
        foreach (var p in Enabled)
        {
            if (!Status.TryGetValue(p.Kind, out var st) || !st.Installed) continue;
            try
            {
                var found = await p.ListMachinesAsync(ct);
                var r = InventorySync.Merge(vault.Machines, p.Kind, found, DateTime.UtcNow);
                vault.SaveMachines(r.Changed);
                summary.Add($"{p.DisplayName}: {found.Count} máquinas ({r.Added} nuevas{(r.Missing > 0 ? $", {r.Missing} no encontradas" : "")})");
            }
            catch (Exception ex) when (ex is HypervisorException or IOException or UnauthorizedAccessException)
            {
                summary.Add($"{p.DisplayName}: error — {ex.Message}");
            }
        }
        return summary.Count == 0 ? "No se ha detectado ningún hipervisor." : string.Join(" · ", summary);
    }

    /// <summary>Detailed refresh of one VM (guest IP, snapshots, state).</summary>
    public async Task RefreshAsync(Machine m, CancellationToken ct = default)
    {
        var p = For(m.Hypervisor);
        if (p is null) return;
        var d = await p.RefreshAsync(m, ct);
        if (d is null) { if (m.State != MachineState.Missing) { m.State = MachineState.Missing; vault.Save(m); } return; }
        if (d.Info.IpAddresses.Count == 0 && d.State == MachineState.Running) d.Info.IpAddresses = m.Detected.IpAddresses;
        d.Info.RefreshedUtc = DateTime.UtcNow;
        m.Detected = d.Info;
        m.State = d.State;
        m.ConfigPath = d.ConfigPath ?? m.ConfigPath;
        m.LastSeenUtc = DateTime.UtcNow;
        vault.Save(m);
    }

    public async Task ExecuteAsync(Machine m, MachineAction action, CancellationToken ct = default)
    {
        var p = For(m.Hypervisor) ?? throw new HypervisorException("Las máquinas manuales no tienen hipervisor asociado.");
        await p.ExecuteAsync(m, action, ct);
        m.LastUsedUtc = DateTime.UtcNow;
        vault.Save(m);
        if (action != MachineAction.OpenConsole)
        {
            await Task.Delay(1500, ct);
            await RefreshAsync(m, ct);
        }
    }
}

/// <summary>Encrypted backups: manual, automatic (on unlock when due) and rotation.</summary>
public sealed class BackupService(VaultService vault, SettingsService settings, AppPaths paths)
{
    public string Folder => string.IsNullOrWhiteSpace(settings.Current.BackupFolder) ? paths.DefaultBackupDir : settings.Current.BackupFolder!;

    public async Task<string> BackupNowAsync(string? target = null)
    {
        var file = target ?? Path.Combine(Folder, $"vmvault-{DateTime.Now:yyyyMMdd-HHmmss}.vmvbak");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await vault.BackupToAsync(file);
        settings.Current.LastBackupUtc = DateTime.UtcNow;
        settings.Save();
        if (target is null) Rotate();
        return file;
    }

    public async Task<string?> AutoBackupIfDueAsync()
    {
        var s = settings.Current;
        if (!s.AutoBackupEnabled || !vault.IsUnlocked) return null;
        if (s.LastBackupUtc is { } last && DateTime.UtcNow - last < TimeSpan.FromDays(Math.Max(1, s.AutoBackupDays))) return null;
        return await BackupNowAsync();
    }

    public IEnumerable<FileInfo> List() => Directory.Exists(Folder)
        ? new DirectoryInfo(Folder).EnumerateFiles("*.vmvbak").OrderByDescending(f => f.LastWriteTimeUtc)
        : Enumerable.Empty<FileInfo>();

    void Rotate()
    {
        // only rotates automatic backups; "antes-de-restaurar" safety copies are never removed
        foreach (var f in List().Where(f => f.Name.StartsWith("vmvault-", StringComparison.Ordinal)).Skip(Math.Max(1, settings.Current.BackupsToKeep)))
            try { f.Delete(); } catch (IOException) { }
    }
}
