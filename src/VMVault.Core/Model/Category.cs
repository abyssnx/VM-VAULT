namespace VMVault.Core.Model;

public sealed class Category
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public Guid? ParentId { get; set; }

    public static IReadOnlyList<string> Defaults { get; } = new[]
    {
        "Pentesting", "Active Directory", "Windows", "Linux", "Firewall", "Comunicaciones", "Malware Analysis", "CTF"
    };
}
