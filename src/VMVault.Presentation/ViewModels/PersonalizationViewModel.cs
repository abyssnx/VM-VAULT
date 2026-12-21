using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VMVault.Presentation.Services;

namespace VMVault.Presentation.ViewModels;

/// <summary>
/// Look and layout preferences. Shared by the first-run assistant and Configuración → Personalización;
/// every change is saved and applied immediately so the user sees the result.
/// </summary>
public sealed partial class PersonalizationViewModel : ObservableObject
{
    public sealed record Preset(string Key, string Glyph, string Title, string Description);

    /// <summary>One row of the sidebar editor: show or hide the page and move it up or down.</summary>
    public sealed partial class NavToggle(PersonalizationViewModel owner, NavItem item) : ObservableObject
    {
        public NavItem Item => item;
        public string Title => item.Title;
        public string Glyph => item.Glyph;
        public bool CanHide => item.CanHide;
        public string MoveUpName => $"Subir {item.Title}";
        public string MoveDownName => $"Bajar {item.Title}";
        /// <summary>Why a ticked hypervisor page may still not appear in the sidebar.</summary>
        public string Detail => item.Hypervisor is { } k && !owner._main.Inventory.IsEnabled(k) ? "módulo desactivado" : "";
        public bool Visible
        {
            get => !item.CanHide || !owner.S.HiddenNav.Contains(item.Page.ToString());
            set
            {
                if (!item.CanHide) return;
                owner.S.HiddenNav.Remove(item.Page.ToString());
                if (!value) owner.S.HiddenNav.Add(item.Page.ToString());
                owner.Save();
                OnPropertyChanged();
            }
        }
        public bool CanMoveUp => owner.NavToggles.IndexOf(this) > 0;
        public bool CanMoveDown => owner.NavToggles.IndexOf(this) < owner.NavToggles.Count - 1;
        [RelayCommand] void MoveUp() => owner.Move(this, -1);
        [RelayCommand] void MoveDown() => owner.Move(this, +1);
        internal void RefreshState()
        {
            OnPropertyChanged(nameof(CanMoveUp)); OnPropertyChanged(nameof(CanMoveDown));
            OnPropertyChanged(nameof(Visible)); OnPropertyChanged(nameof(Detail));
        }
    }

    /// <summary>Switches a hypervisor module on or off: off means it is not queried and its pages and machines are hidden (data is kept).</summary>
    public sealed partial class ModuleToggle(PersonalizationViewModel owner, VMVault.Core.Abstractions.IHypervisorProvider p) : ObservableObject
    {
        public string Title => p.DisplayName;
        public string Detail => owner._main.Inventory.Status.TryGetValue(p.Kind, out var st)
            ? st.Installed ? "detectado" : "no detectado" : "";
        public bool Enabled
        {
            get => owner._main.Inventory.IsEnabled(p.Kind);
            set
            {
                owner.S.DisabledHypervisors.Remove(p.Kind.ToString());
                if (!value) owner.S.DisabledHypervisors.Add(p.Kind.ToString());
                owner.Save();
                OnPropertyChanged();
                foreach (var t in owner.NavToggles) t.RefreshState(); // "módulo desactivado" notes
                if (value) _ = owner._main.RefreshInventory();
            }
        }
    }

    readonly MainViewModel _main;
    internal AppSettings S => _main.Settings.Current;

    public PersonalizationViewModel(MainViewModel main)
    {
        _main = main;
        NavToggles = new(main.OrderedNav.Select(n => new NavToggle(this, n)));
        Modules = main.Inventory.Providers.Select(p => new ModuleToggle(this, p)).ToList();
    }

    public IReadOnlyList<Preset> Presets { get; } =
    [
        new("Overview", "", "Panel general", "Empieza en el resumen y muestra las máquinas como tarjetas. Ideal si tienes pocos laboratorios."),
        new("Technical", "", "Técnico", "Empieza en la lista de máquinas, en tabla compacta. Para muchos laboratorios y trabajo con teclado."),
        new("Credentials", "", "Credenciales primero", "Empieza en las credenciales para copiar usuarios y contraseñas al momento."),
    ];

    public IReadOnlyList<KeyValuePair<string, string>> Themes { get; } = [new("Dark", "Oscuro"), new("Light", "Claro")];
    public IReadOnlyList<AccentOption> Accents => AccentOption.All;
    public IReadOnlyList<KeyValuePair<string, string>> Densities { get; } = [new("Normal", "Normal"), new("Compact", "Compacta")];
    public IReadOnlyList<KeyValuePair<double, string>> Scales { get; } = [new(0.9, "90 %"), new(1.0, "100 %"), new(1.1, "110 %"), new(1.25, "125 %")];
    public IReadOnlyList<KeyValuePair<string, string>> Views { get; } = [new("Table", "Tabla"), new("Cards", "Tarjetas")];
    public IReadOnlyList<NavItem> StartPages => _main.Nav;
    /// <summary>Every sidebar page in the user's order (Configuración can be moved but not hidden).</summary>
    public System.Collections.ObjectModel.ObservableCollection<NavToggle> NavToggles { get; }
    public IReadOnlyList<ModuleToggle> Modules { get; }

    public string Theme { get => S.Theme; set { S.Theme = value; Save(); _main.Appearance.ApplyTheme(value); OnPropertyChanged(); } }
    public string Accent { get => S.Accent; set { S.Accent = value; Save(); _main.Appearance.ApplyAppearance(); OnPropertyChanged(); } }
    public string Density { get => S.Density; set { S.Density = value; Save(); _main.Appearance.ApplyAppearance(); OnPropertyChanged(); } }
    public double UiScale { get => S.UiScale; set { S.UiScale = value; Save(); OnPropertyChanged(); } }
    public string MachinesView { get => S.MachinesView; set { S.MachinesView = value; Save(); OnPropertyChanged(); } }
    public NavPage StartPage
    {
        get => Enum.TryParse<NavPage>(S.StartPage, out var p) ? p : NavPage.Dashboard;
        set { S.StartPage = value.ToString(); Save(); OnPropertyChanged(); }
    }

    internal void Save() => _main.Settings.Save();

    internal void Move(NavToggle t, int delta)
    {
        int from = NavToggles.IndexOf(t), to = from + delta;
        if (from < 0 || to < 0 || to >= NavToggles.Count) return;
        NavToggles.Move(from, to);
        S.NavOrder = NavToggles.Select(x => x.Item.Page.ToString()).ToList();
        Save();
        foreach (var x in NavToggles) x.RefreshState();
    }

    /// <summary>Default order and every page shown again (hypervisor modules are not touched).</summary>
    [RelayCommand]
    void ResetSidebar()
    {
        S.NavOrder.Clear();
        S.HiddenNav.Clear();
        Save();
        NavToggles.Clear();
        foreach (var n in _main.OrderedNav) NavToggles.Add(new NavToggle(this, n));
        _main.Notify("Barra lateral restablecida: orden original y todos los apartados visibles.");
    }

    [RelayCommand]
    void ApplyPreset(string key)
    {
        (StartPage, MachinesView, Density) = key switch
        {
            "Technical" => (NavPage.AllMachines, "Table", "Compact"),
            "Credentials" => (NavPage.Credentials, "Table", "Normal"),
            _ => (NavPage.Dashboard, "Cards", "Normal"),
        };
        foreach (var t in NavToggles.Where(t => !t.Visible && t.Item.Page == StartPage)) t.Visible = true; // start page must be reachable
        _main.Notify($"Estilo «{Presets.First(p => p.Key == key).Title}» aplicado. Puedes ajustarlo en Configuración → Personalización.");
    }
}

/// <summary>Accent colours offered in Personalización. <see cref="Rgb"/> is null for the operating system's accent.</summary>
public sealed record AccentOption(string Key, string Name, uint? Rgb)
{
    public static readonly IReadOnlyList<AccentOption> All =
    [
        new("Blue", "Azul VM Vault", 0x2563EB),
        new("Teal", "Verde azulado", 0x0D9488),
        new("Green", "Verde", 0x16A34A),
        new("Violet", "Violeta", 0x7C3AED),
        new("Orange", "Naranja", 0xEA580C),
        new("Red", "Rojo", 0xDC2626),
        new("Slate", "Grafito", 0x475569),
        new("Windows", "Color del sistema", null),
    ];

    public static uint RgbOf(string key) => All.FirstOrDefault(a => a.Key == key)?.Rgb ?? All[0].Rgb!.Value;
}
