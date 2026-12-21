namespace VMVault.Presentation.ViewModels;

/// <summary>
/// Pure sidebar rules, kept apart from <see cref="MainViewModel"/> so they can be tested:
/// the user's order (with pages added by newer versions slotted in), what is shown and where the separators go.
/// </summary>
public static class SidebarLayout
{
    /// <summary>
    /// Applies a saved order (page names) to the default list. Unknown or repeated names are ignored; a page missing
    /// from the saved order (for example one added in a later version) goes right after the page that precedes it by default.
    /// </summary>
    public static List<NavItem> Order(IReadOnlyList<NavItem> defaults, IEnumerable<string>? saved)
    {
        var byName = defaults.ToDictionary(n => n.Page.ToString());
        var result = new List<NavItem>();
        foreach (var name in saved ?? [])
            if (byName.TryGetValue(name, out var item) && !result.Contains(item)) result.Add(item);
        for (int i = 0; i < defaults.Count; i++)
        {
            if (result.Contains(defaults[i])) continue;
            int at = i == 0 ? 0 : result.IndexOf(defaults[i - 1]) + 1; // previous default is already placed
            result.Insert(at, defaults[i]);
        }
        return result;
    }

    /// <summary>
    /// The items to show, in order. A hideable page listed in <paramref name="hidden"/> or rejected by <paramref name="available"/>
    /// is left out; Configuración is always kept. A separator is drawn where the group changes between two shown items.
    /// </summary>
    public static List<NavItem> Visible(IEnumerable<NavItem> ordered, ICollection<string> hidden, Func<NavItem, bool> available)
    {
        var result = new List<NavItem>();
        foreach (var n in ordered)
        {
            if (n.CanHide && (hidden.Contains(n.Page.ToString()) || !available(n))) continue;
            result.Add(n with { SectionStart = result.Count > 0 && result[^1].Group != n.Group });
        }
        return result;
    }

    /// <summary>The saved start page when it is shown, otherwise Inicio, otherwise the first shown page.</summary>
    public static NavPage StartPage(IReadOnlyList<NavItem> visible, string? saved)
    {
        if (Enum.TryParse<NavPage>(saved, out var p) && visible.Any(n => n.Page == p)) return p;
        return visible.Any(n => n.Page == NavPage.Dashboard) ? NavPage.Dashboard : visible.Count > 0 ? visible[0].Page : NavPage.Settings;
    }
}
