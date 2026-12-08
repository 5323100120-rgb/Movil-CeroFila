using Microsoft.Maui.ApplicationModel;
using FilaCero.Mobile.Services;

namespace FilaCero.Mobile.Pages;

public partial class HomePage : ContentPage
{
    private readonly AppState _state;
    private readonly SettingsPage _settings;

    public HomePage(AppState state, SettingsPage settings)
    {
        InitializeComponent();
        _state = state;
        _settings = settings;
        _state.Changed += (_, _) => Draw();
        Draw();
    }

    private void Draw()
    {
        ConnectionLabel.Text = "● " + _state.ConnectionStatus.ToUpperInvariant();
        GreetingLabel.Text = _state.User is null
            ? "Bienvenido a FilaCero"
            : $"Hola, {_state.User.NombreCompleto.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "usuario"} 👋";
        SubtitleLabel.Text = "Organiza tus visitas de forma más rápida y cómoda.";
        AppointmentCount.Text = _state.Appointments.Count.ToString();
        var next = _state.Appointments
            .Where(x => x.EstadoRegistro == "Agendada" &&
                DateTime.TryParse($"{x.Fecha}T{x.Hora}", out var date) && date >= DateTime.Now)
            .OrderBy(x => x.Fecha).ThenBy(x => x.Hora).FirstOrDefault();
        NextAppointment.Text = next?.FechaBonita ?? "—";
        NextAppointmentHint.Text = next is null ? "Sin citas próximas" : $"{next.HoraCorta} · {next.SucursalNombre}";
        HeroStatus.Text = next is null
            ? "Selecciona una sucursal, reserva horario y consulta tus citas desde tu cuenta."
            : $"Próxima cita: {next.SucursalNombre} · {next.FechaBonita} · {next.HoraCorta}";
        NoticeLabel.Text = _state.Notice;
    }

    private void OpenBooking(object sender, EventArgs e) => (Shell.Current as MainTabsPage)?.GoTo("agendar");
    private void OpenAppointments(object sender, EventArgs e) => (Shell.Current as MainTabsPage)?.GoTo("citas");
    private void OpenFolio(object sender, EventArgs e) => (Shell.Current as MainTabsPage)?.GoTo("citas");
    private async void OpenMaps(object sender, EventArgs e)
    {
        try
        {
            await Browser.Default.OpenAsync("https://www.google.com/maps/search/?api=1&query=clinicas%20medicas");
        }
        catch (Exception ex) { await DisplayAlert("Google Maps", ex.Message, "Aceptar"); }
    }
    private async void OpenSettings(object sender, EventArgs e)
    {
        await Navigation.PushModalAsync(new NavigationPage(_settings));
    }

    private async void LogoutClicked(object? sender, EventArgs e)
    {
        LogoutButton.IsEnabled = false;
        try
        {
            if (await DisplayAlertAsync("Cerrar sesión", "¿Deseas salir de esta cuenta?", "Salir", "Cancelar")
                && _state.IsAuthenticated)
                await _state.SignOutAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("Cuenta", "No se pudo cerrar la sesión. Inténtalo nuevamente.", "Aceptar");
        }
        finally
        {
            LogoutButton.IsEnabled = true;
        }
    }
}
