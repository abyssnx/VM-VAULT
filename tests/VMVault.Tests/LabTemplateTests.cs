using VMVault.Core.Model;

namespace VMVault.Tests;

public class LabTemplateTests
{
    [Fact]
    public void ActiveDirectoryTemplateBuildsLinkedRecords()
    {
        var ad = LabTemplates.All.Single(t => t.Key == "ad");
        var existing = new Category { Name = "active directory" };
        var r = LabTemplates.Instantiate(ad, " LAB1 ", "lab.local", [existing]);

        Assert.Null(r.NewCategory); // reuses the existing category
        Assert.Equal(["LAB1-DC01", "LAB1-WS01", "LAB1-WS02"], r.Machines.Select(m => m.Name));
        Assert.All(r.Machines, m => { Assert.True(m.IsManual); Assert.Equal(existing.Id, m.CategoryId); Assert.Equal("lab.local", m.Domain); Assert.Contains("LAB1", m.Tags); });
        Assert.All(r.Credentials, c => { Assert.Contains(r.Machines, m => m.Id == c.MachineId); Assert.True(c.Password.IsEmpty); });
        Assert.Equal("lab.local", r.Credentials.First(c => c.AccountType == AccountType.DomainAdmin).Domain);
        Assert.Null(r.Credentials.First(c => c.AccountType == AccountType.LocalAdmin).Domain);
    }

    [Fact]
    public void CreatesCategoryWhenMissingAndRejectsEmptyName()
    {
        var t = LabTemplates.All.Single(t => t.Key == "pentest");
        var r = LabTemplates.Instantiate(t, "CTF 7", null, []);
        Assert.Equal("Pentesting", r.NewCategory!.Name);
        Assert.All(r.Machines, m => Assert.Contains("CTF-7", m.Tags));
        Assert.Throws<ArgumentException>(() => LabTemplates.Instantiate(t, "  ", null, []));
    }
}
