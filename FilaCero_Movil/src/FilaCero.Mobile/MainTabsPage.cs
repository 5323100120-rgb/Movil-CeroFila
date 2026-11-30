using FilaCero.Mobile.Pages;
using FilaCero.Mobile.Services;

namespace FilaCero.Mobile;

/// <summary>Las cuatro secciones principales de la PWA adaptadas a navegación nativa.</summary>
public sealed class MainTabsPage : Shell
{
    private readonly TabBar _tabs;
    private readonly FolioPage _folio;
    private bool _openingFolio;

    public MainTabsPage(HomePage home, TicketPage citas, BookingPage booking,
        TriagePage triaje, FolioPage folio)
    {
        _folio = folio;
        BackgroundColor = Color.FromArgb("#F2F8FA");
        FlyoutBehavior = FlyoutBehavior.Disabled;
        Shell.SetNavBarIsVisible(this, false);
        Shell.SetTabBarBackgroundColor(this, Colors.White);
        Shell.SetTabBarForegroundColor(this, Color.FromArgb("#087E87"));
        Shell.SetTabBarTitleColor(this, Color.FromArgb("#087E87"));
        Shell.SetTabBarUnselectedColor(this, Color.FromArgb("#52677B"));

        _tabs = new TabBar { Route = "principal" };
        _tabs.Items.Add(CreateTab("Inicio", "tab_inicio.png", "inicio", home));
        _tabs.Items.Add(CreateTab("Citas", "tab_turno.png", "citas", citas));
        _tabs.Items.Add(CreateTab("Agendar", "tab_agendar.png", "agendar", booking));
        _tabs.Items.Add(CreateTab("Triaje", "tab_triaje.png", "triaje", triaje));
        Shell.SetTabBarIsVisible(_folio, false);
        Shell.SetNavBarIsVisible(_folio, false);
        Items.Add(_tabs);
    }

    private static Tab CreateTab(string title, string icon, string route, ContentPage page)
    {
        Shell.SetNavBarIsVisible(page, false);
        return new Tab
        {
            Title = title, Route = route, Icon = icon,
            Items = { new ShellContent { Title = title, Route = route + "_contenido", Content = page } }
        };
    }

    public async Task OpenFolioAsync()
    {
        if (_openingFolio || Navigation.NavigationStack.Contains(_folio)) return;
        _openingFolio = true;
        try { await Navigation.PushAsync(_folio); }
        finally { _openingFolio = false; }
    }

    public void GoTo(string route)
    {
        var tab = _tabs.Items.FirstOrDefault(item => item.Route == route);
        if (tab is not null) _tabs.CurrentItem = tab;
    }
}
