using Microsoft.Extensions.DependencyInjection;
using FilaCero.Mobile.Pages;
using FilaCero.Mobile.Services;

namespace FilaCero.Mobile;

public partial class App : Application
{
    private readonly IServiceProvider _services;
    public App(IServiceProvider services)
    {
        InitializeComponent();
        UserAppTheme = AppTheme.Light;
        _services = services;
    }
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var login = _services.GetRequiredService<RegisterPage>();
        var window = new Window(login);
        var state = _services.GetRequiredService<AppState>();
        bool returningToLogin = false;
        state.Changed += async (_, _) =>
        {
            if (!state.IsAuthenticated && window.Page is MainTabsPage tabs && !returningToLogin)
            {
                returningToLogin = true;
                try
                {
                    if (tabs.Navigation.NavigationStack.Count > 1)
                        await tabs.Navigation.PopToRootAsync(false);
                }
                catch (Exception) { /* La sesión debe cerrarse aunque falle la navegación. */ }
                finally
                {
                    login.ResetForm();
                    window.Page = login;
                    returningToLogin = false;
                }
            }
        };
        return window;
    }

    public void ShowHome(Window window)
    {
        if (!_services.GetRequiredService<AppState>().IsAuthenticated) return;
        var tabs = _services.GetRequiredService<MainTabsPage>();
        tabs.GoTo("inicio");
        window.Page = tabs;
    }
}
