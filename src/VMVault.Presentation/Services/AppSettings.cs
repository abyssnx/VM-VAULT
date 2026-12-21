using System.IO;
using System.Text.Json;
using VMVault.Hypervisors;

namespace VMVault.Presentation.Services;

/// <summary>Non-secret preferences, stored as plain JSON next to the vault (needed before unlock: theme, paths).</summary>
public sealed class AppSettings
{
    public string Theme { get; set; } = "Dark";
    public int AutoLockMinutes { get; set; } = 10;
    public bool LockOnSessionLock { get; set; } = true;
    public bool LockOnMinimize { get; set; }
    public int ClipboardClearSeconds { get; set; } = 20;
    public int RevealSeconds { get; set; } = 10;
    public bool MinimizeToTray { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; }
    public bool RefreshInventoryOnUnlock { get; set; } = true;
    public string MachinesView { get; set; } = "Table";
    // ---- personalization (first-run assistant and Configuración → Personalización) ----
    public bool PersonalizationDone { get; set; }
    public string Accent { get; set; } = "Blue";
    public string Density { get; set; } = "Normal";
    public double UiScale { get; set; } = 1.0;
    public string StartPage { get; set; } = "Dashboard";
    public List<string> HiddenNav { get; set; } = new();
    /// <summary>Sidebar order chosen by the user (NavPage names); empty means the default order.</summary>
    public List<string> NavOrder { get; set; } = new();
    /// <summary>Hypervisor modules the user switched off (HypervisorKind names): not queried, not shown.</summary>
    public List<string> DisabledHypervisors { get; set; } = new();
    public string? VBoxManagePath { get; set; }
    public string? VmrunPath { get; set; }
    public List<string> VmwareSearchFolders { get; set; } = new();
    public bool AutoBackupEnabled { get; set; } = true;
    public string? BackupFolder { get; set; }
    public int AutoBackupDays { get; set; } = 1;
    public int BackupsToKeep { get; set; } = 10;
    public DateTime? LastBackupUtc { get; set; }
    public string? SshClient { get; set; }

    public HypervisorOptions ToHypervisorOptions() => new() { VBoxManagePath = VBoxManagePath, VmrunPath = VmrunPath, VmwareSearchFolders = VmwareSearchFolders };
}

public sealed class SettingsService
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    readonly string _file;
    public AppSettings Current { get; private set; }
    public event Action? Changed;

    public SettingsService(AppPaths paths)
    {
        _file = Path.Combine(paths.DataDir, "settings.json");
        Current = Load();
    }

    AppSettings Load()
    {
        try { return File.Exists(_file) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_file)) ?? new() : new(); }
        catch (JsonException) { return new(); } // corrupt preferences must not block access to the vault
    }

    public void Save()
    {
        var tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(Current, Json));
        File.Move(tmp, _file, overwrite: true);
        Changed?.Invoke();
    }
}

/// <summary>Application data stays outside the install folder so updates/uninstall never touch the vault.</summary>
public sealed class AppPaths
{
    public string DataDir { get; }
    public bool Portable { get; }
    public string VaultFile => Path.Combine(DataDir, "vault.vmvault");
    public string DefaultBackupDir => Path.Combine(DataDir, "Backups");

    public AppPaths()
    {
        var exeDir = AppContext.BaseDirectory;
        Portable = File.Exists(Path.Combine(exeDir, "portable.flag"));
        DataDir = Portable ? Path.Combine(exeDir, "Data") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VMVault");
        CreatePrivateDir(DataDir);
    }

    /// <summary>On Linux and macOS the data folder is readable only by its owner (0700); on Windows it inherits the profile's ACL.</summary>
    static void CreatePrivateDir(string dir)
    {
        if (OperatingSystem.IsWindows()) { Directory.CreateDirectory(dir); return; }
        Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>Explicit data folder (tests): never the user's real vault location.</summary>
    public AppPaths(string dataDir)
    {
        DataDir = dataDir;
        Portable = true;
        CreatePrivateDir(DataDir);
    }
}
