using VMVault.Presentation.ViewModels;

namespace VMVault.Tests;

/// <summary>Sidebar personalization rules (order, hidden pages, separators, start page).</summary>
public class SidebarLayoutTests
{
    static readonly IReadOnlyList<NavItem> Defaults =
    [
        new(NavPage.Dashboard, "", "Inicio", 0),
        new(NavPage.AllMachines, "", "Todas las máquinas", 1),
        new(NavPage.VMware, "", "VMware", 1),
        new(NavPage.VirtualBox, "", "VirtualBox", 1),
        new(NavPage.Servers, "", "Servidores", 1),
        new(NavPage.Credentials, "", "Credenciales", 2),
        new(NavPage.Backups, "", "Copias de seguridad", 3),
        new(NavPage.Settings, "", "Configuración", 3),
    ];

    static List<NavPage> Pages(IEnumerable<NavItem> items) => items.Select(n => n.Page).ToList();

    [Fact]
    public void EmptyOrderKeepsDefaults()
    {
        Assert.Equal(Pages(Defaults), Pages(SidebarLayout.Order(Defaults, [])));
        Assert.Equal(Pages(Defaults), Pages(SidebarLayout.Order(Defaults, null)));
    }

    [Fact]
    public void SavedOrderIsApplied_UnknownAndRepeatedNamesIgnored()
    {
        string[] saved = ["Settings", "VirtualBox", "Bogus", "Servers", "VirtualBox", "Dashboard", "AllMachines", "VMware", "Credentials", "Backups"];
        Assert.Equal(new[] { NavPage.Settings, NavPage.VirtualBox, NavPage.Servers, NavPage.Dashboard, NavPage.AllMachines, NavPage.VMware, NavPage.Credentials, NavPage.Backups },
            Pages(SidebarLayout.Order(Defaults, saved)));
    }

    [Fact]
    public void PageMissingFromSavedOrderGoesAfterItsDefaultPredecessor()
    {
        // Saved by an older version that had no "Servidores": it must appear after VirtualBox, wherever the user moved it.
        string[] saved = ["VirtualBox", "Dashboard", "AllMachines", "VMware", "Credentials", "Backups", "Settings"];
        Assert.Equal(new[] { NavPage.VirtualBox, NavPage.Servers, NavPage.Dashboard, NavPage.AllMachines, NavPage.VMware, NavPage.Credentials, NavPage.Backups, NavPage.Settings },
            Pages(SidebarLayout.Order(Defaults, saved)));
        // First default page missing: goes first.
        Assert.Equal(NavPage.Dashboard, SidebarLayout.Order(Defaults, ["Settings", "Backups"])[0].Page);
    }

    [Fact]
    public void EveryPageCanBeHiddenExceptSettings()
    {
        var hidden = Defaults.Select(n => n.Page.ToString()).ToList();
        Assert.Equal(new[] { NavPage.Settings }, Pages(SidebarLayout.Visible(Defaults, hidden, _ => true)));
        Assert.All(Defaults.Where(n => n.Page != NavPage.Settings), n => Assert.True(n.CanHide));
    }

    [Fact]
    public void UnavailableHypervisorPagesAreLeftOut()
    {
        var shown = SidebarLayout.Visible(Defaults, [], n => n.Hypervisor != VMVault.Core.Model.HypervisorKind.VMware);
        Assert.DoesNotContain(NavPage.VMware, Pages(shown));
        Assert.Contains(NavPage.VirtualBox, Pages(shown));
    }

    [Fact]
    public void SeparatorsFollowGroupChangesBetweenShownItems()
    {
        var shown = SidebarLayout.Visible(Defaults, ["AllMachines", "VMware", "VirtualBox", "Servers"], _ => true);
        // Inicio | Credenciales | Copias, Configuración
        Assert.Equal(new[] { false, true, true, false }, shown.Select(n => n.SectionStart).ToList());

        var mixed = SidebarLayout.Visible(SidebarLayout.Order(Defaults, ["Credentials", "VirtualBox", "VMware", "Dashboard", "AllMachines", "Servers", "Backups", "Settings"]), [], _ => true);
        Assert.False(mixed[0].SectionStart);
        Assert.True(mixed[1].SectionStart);  // Credenciales → VirtualBox
        Assert.False(mixed[2].SectionStart); // VirtualBox → VMware (same group)
    }

    [Fact]
    public void StartPageFallsBackWhenHidden()
    {
        var all = SidebarLayout.Visible(Defaults, [], _ => true);
        Assert.Equal(NavPage.Credentials, SidebarLayout.StartPage(all, "Credentials"));
        Assert.Equal(NavPage.Dashboard, SidebarLayout.StartPage(all, "garbage"));

        var noHome = SidebarLayout.Visible(Defaults, ["Dashboard", "Credentials"], _ => true);
        Assert.Equal(NavPage.AllMachines, SidebarLayout.StartPage(noHome, "Credentials"));
    }
}
