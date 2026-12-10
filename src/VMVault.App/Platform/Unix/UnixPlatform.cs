using System.Diagnostics;
using VMVault.Presentation.Platform;
using VMVault.Presentation.Services;

namespace VMVault.App;

/// <summary>Linux and macOS: browser and file manager through xdg-open / open. Terminal and RDP clients come with the Linux module.</summary>
public class UnixConnectionLauncher : IConnectionLauncher
{
    protected static string Opener => OperatingSystem.IsMacOS() ? "/usr/bin/open" : FindOnPath("xdg-open") ?? "xdg-open";

    public static string? FindOnPath(string exe) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "/usr/local/bin:/usr/bin:/bin").Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathRooted).Select(d => Path.Combine(d, exe)).FirstOrDefault(File.Exists); // relative entries ignored

    public virtual string Describe() => $"Navegador y carpetas: {(OperatingSystem.IsMacOS() || FindOnPath("xdg-open") is not null ? "disponible" : "xdg-open no encontrado")}";

    public virtual bool CanSsh => false;
    public virtual bool CanRdp => false;

    public virtual void Ssh(string host, int port, string? user) =>
        throw new InvalidOperationException("La apertura de SSH desde VM Vault aún no está disponible en este sistema. Copia el usuario y conéctate desde tu terminal.");

    public virtual void Rdp(string host, int port) =>
        throw new InvalidOperationException("La apertura de RDP desde VM Vault aún no está disponible en este sistema.");

    public void Web(string url) => Start(Opener, ConnectionGuards.WebUri(url).AbsoluteUri);

    public void OpenFolder(string path) => Start(Opener, ConnectionGuards.FolderOf(path));

    protected static void Start(string file, params string[] args)
    {
        var psi = new ProcessStartInfo(file) { UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try { Process.Start(psi)?.Dispose(); }
        catch (System.ComponentModel.Win32Exception ex) { throw new InvalidOperationException($"No se pudo ejecutar {Path.GetFileName(file)}: {ex.Message}"); }
    }
}
