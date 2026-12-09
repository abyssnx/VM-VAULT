namespace VMVault.Core.Model;

/// <summary>
/// Built-in lab layouts that create several manual machine records at once, with the usual accounts
/// already listed (user names only: passwords are always entered by the user afterwards).
/// </summary>
public static class LabTemplates
{
    public sealed record Account(string Title, string Username, AccountType Type, bool UsesDomain = false, string? Service = null, int? Port = null);
    public sealed record Node(string Name, string Os, string Role, Account[] Accounts, int? Ssh = null, int? Rdp = null, string? Web = null);
    public sealed record Template(string Key, string Glyph, string Title, string Description, string Category, bool AsksDomain, Node[] Nodes);

    public static IReadOnlyList<Template> All { get; } =
    [
        new("ad", "", "Active Directory", "Controlador de dominio y dos clientes Windows unidos al dominio.", "Active Directory", true,
        [
            new("DC01", "Windows Server 2022", "Controlador de dominio, DNS", [new("Administrador del dominio", "Administrator", AccountType.DomainAdmin, true), new("DSRM", "Administrator", AccountType.LocalAdmin)], Rdp: 3389),
            new("WS01", "Windows 11", "Cliente unido al dominio", [new("Usuario del dominio", "user1", AccountType.DomainUser, true), new("Administrador local", "Administrator", AccountType.LocalAdmin)], Rdp: 3389),
            new("WS02", "Windows 11", "Cliente unido al dominio", [new("Usuario del dominio", "user2", AccountType.DomainUser, true), new("Administrador local", "Administrator", AccountType.LocalAdmin)], Rdp: 3389),
        ]),
        new("pentest", "", "Pentesting", "Máquina atacante y dos objetivos, Linux y Windows.", "Pentesting", false,
        [
            new("Kali", "Kali Linux", "Atacante", [new("Usuario Kali", "kali", AccountType.Ssh, Service: "SSH", Port: 22)], Ssh: 22),
            new("Objetivo-Linux", "Linux", "Objetivo", [new("root", "root", AccountType.Root, Service: "SSH", Port: 22)], Ssh: 22),
            new("Objetivo-Windows", "Windows", "Objetivo", [new("Administrador local", "Administrator", AccountType.LocalAdmin, Service: "RDP", Port: 3389)], Rdp: 3389),
        ]),
        new("firewall", "", "Firewall y red", "Cortafuegos con LAN y DMZ: firewall, cliente y servidor publicado.", "Firewall", false,
        [
            new("FW", "pfSense / OPNsense", "Cortafuegos perimetral", [new("Administración web", "admin", AccountType.WebApp, Service: "HTTPS", Port: 443)], Web: "https://"),
            new("Cliente-LAN", "Linux / Windows", "Cliente en la LAN", [new("Usuario local", "user", AccountType.LocalUser)]),
            new("Servidor-DMZ", "Linux", "Servicio publicado en la DMZ", [new("root", "root", AccountType.Root, Service: "SSH", Port: 22)], Ssh: 22),
        ]),
        new("malware", "", "Análisis de malware", "Estación Windows de análisis y REMnux en una red aislada.", "Malware Analysis", false,
        [
            new("FLARE", "Windows 10/11 (FLARE-VM)", "Análisis estático y dinámico", [new("Analista", "analyst", AccountType.LocalAdmin)], Rdp: 3389),
            new("REMnux", "REMnux", "Servicios de red simulados y análisis", [new("REMnux", "remnux", AccountType.Ssh, Service: "SSH", Port: 22)], Ssh: 22),
        ]),
    ];

    public sealed record Result(IReadOnlyList<Machine> Machines, IReadOnlyList<Credential> Credentials, Category? NewCategory);

    /// <summary>Builds the records; the caller saves them. Reuses the template's category if it exists (case-insensitive).</summary>
    public static Result Instantiate(Template t, string labName, string? domain, IEnumerable<Category> categories)
    {
        var lab = labName.Trim();
        if (lab.Length == 0) throw new ArgumentException("El laboratorio necesita un nombre.");
        var dom = string.IsNullOrWhiteSpace(domain) ? null : domain.Trim();
        var category = categories.FirstOrDefault(c => c.ParentId is null && string.Equals(c.Name, t.Category, StringComparison.OrdinalIgnoreCase));
        var created = category is null ? new Category { Name = t.Category } : null;
        var catId = (category ?? created)!.Id;
        var tag = lab.Replace(' ', '-');

        var machines = new List<Machine>();
        var creds = new List<Credential>();
        foreach (var n in t.Nodes)
        {
            var m = new Machine
            {
                Hypervisor = HypervisorKind.Manual,
                DisplayName = $"{lab}-{n.Name}",
                OsVersion = n.Os,
                Hostname = n.Name,
                Domain = t.AsksDomain ? dom : null,
                CategoryId = catId,
                Tags = [tag, t.Key],
                SshPort = n.Ssh,
                RdpPort = n.Rdp,
                WebUrl = n.Web,
                Notes = $"## {n.Role}\n\nCreada con la plantilla «{t.Title}». Rellena las contraseñas y las IP.",
            };
            machines.Add(m);
            foreach (var a in n.Accounts)
                creds.Add(new Credential
                {
                    MachineId = m.Id, Title = a.Title, Username = a.Username, AccountType = a.Type,
                    Domain = a.UsesDomain ? dom : null, Service = a.Service, Port = a.Port,
                });
        }
        return new(machines, creds, created);
    }
}
