using VMVault.Core.Model;

namespace VMVault.Core.Abstractions;

/// <summary>A VM as reported by a hypervisor. Never contains guest secrets.</summary>
public sealed class DiscoveredMachine
{
    public required HypervisorKind Hypervisor { get; init; }
    public required string ExternalId { get; init; }
    public string? ConfigPath { get; init; }
    public MachineState State { get; init; }
    public required DetectedInfo Info { get; init; }
}

public sealed record HypervisorStatus(bool Installed, string? Version, string? ToolPath, string? Message);

public enum MachineAction { Start, StartHeadless, ShutdownAcpi, Suspend, OpenConsole }

/// <summary>Plug-in point for each hypervisor. Implementations must never pass secrets on command lines.</summary>
public interface IHypervisorProvider
{
    HypervisorKind Kind { get; }
    string DisplayName { get; }
    Task<HypervisorStatus> DetectAsync(CancellationToken ct = default);
    Task<IReadOnlyList<DiscoveredMachine>> ListMachinesAsync(CancellationToken ct = default);
    /// <summary>Slower per-machine query (guest IP, snapshots). Returns null if machine not found.</summary>
    Task<DiscoveredMachine?> RefreshAsync(Machine machine, CancellationToken ct = default);
    IReadOnlySet<MachineAction> SupportedActions { get; }
    Task ExecuteAsync(Machine machine, MachineAction action, CancellationToken ct = default);
}

/// <summary>Optional: providers that can take and restore snapshots through their official tool.</summary>
public interface ISnapshotSupport
{
    Task TakeSnapshotAsync(Machine machine, string name, CancellationToken ct = default);
    /// <summary>Discards the machine's current state. Callers must confirm with the user and require the VM to be off or suspended.</summary>
    Task RestoreSnapshotAsync(Machine machine, string name, CancellationToken ct = default);

    /// <summary>Snapshot names are passed as separate arguments; this only rejects what a CLI could read as an option.</summary>
    static string ValidName(string name)
    {
        var n = name.Trim();
        if (n.Length is 0 or > 100 || n.StartsWith('-') || n.Any(char.IsControl))
            throw new HypervisorException("Nombre de snapshot no válido (1–100 caracteres, sin empezar por «-»).");
        return n;
    }
}

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, bool TimedOut);

/// <summary>Runs external tools without a shell. Arguments are passed as a list (no string concatenation).</summary>
public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct = default);
    void Launch(string fileName, IReadOnlyList<string> args);
}

public sealed class HypervisorException(string message) : Exception(message);
