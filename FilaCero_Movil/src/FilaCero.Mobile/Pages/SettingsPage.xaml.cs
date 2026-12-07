using FilaCero.Mobile.Services;
using FilaCero.Mobile.Notifications;

namespace FilaCero.Mobile.Pages;

public partial class SettingsPage : ContentPage
{
    private readonly AppState _state;
    private readonly FilaCeroApi _api;
    private readonly AppointmentReminders _reminders;

    public SettingsPage(AppState state, FilaCeroApi api, AppointmentReminders reminders)
    {
        InitializeComponent();
        _state = state;
        _api = api;
        _reminders = reminders;
        _state.Changed += (_, _) => Draw();
        Draw();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _state.InitializeAsync();
        Draw();
    }

    private void Draw()
    {
        ServerLabel.Text = string.IsNullOrWhiteSpace(_state.ServerUrl)
            ? "Falta configurar el dominio HTTPS de la API en ApiConfiguration.cs"
            : _state.ServerUrl;
        SessionLabel.Text = _state.User is null ? "No hay sesión iniciada."
            : $"{_state.User.NombreCompleto} · Usuario";
        ReminderStatusLabel.Text = _reminders.Status;
    }

    private async void EnableRemindersClicked(object sender, EventArgs e)
    {
        AllowReminderButton.IsEnabled = false;
        try
        {
            bool granted = await _reminders.RequestPermissionAsync();
            if (granted && _state.IsAuthenticated)
                await _reminders.SyncAsync(_state.Appointments);
#if ANDROID
            if (granted && !AndroidReminderScheduler.CanScheduleExactly)
            {
                if (await DisplayAlert("Alarmas y recordatorios",
                    "Autoriza las alarmas exactas de FilaCero para recibir el aviso una hora antes. Sin ese permiso, Android puede retrasarlo.",
                    "Abrir ajustes", "Ahora no"))
                    AndroidReminderScheduler.OpenExactAlarmSettings();
                return;
            }
#endif
            await DisplayAlert("Recordatorios", granted
                ? "Recordatorios habilitados para tus próximas citas (una hora antes)."
                : "No se concedió el permiso. Habilita las notificaciones para FilaCero en los ajustes del teléfono.", "Aceptar");
        }
        catch (Exception ex) { await DisplayAlert("Notificaciones", ex.Message, "Aceptar"); }
        finally { AllowReminderButton.IsEnabled = true; Draw(); }
    }

    private async void CheckClicked(object sender, EventArgs e)
    {
        CheckButton.IsEnabled = false;
        try
        {
            var health = await _api.HealthAsync();
            HealthLabel.Text = $"{health.Mensaje} · {health.Estado}";
            _state.SetConnection("Conectado");
        }
        catch (Exception ex)
        {
            HealthLabel.Text = ex.Message;
            _state.SetConnection("Sin conexión");
        }
        finally { CheckButton.IsEnabled = true; }
    }

    private async void LogoutClicked(object sender, EventArgs e)
    {
        if (!_state.IsAuthenticated)
        {
            await DisplayAlert("Cuenta", "No hay una sesión activa.", "Aceptar");
            return;
        }
        if (!await DisplayAlert("Cerrar sesión", "¿Deseas salir de esta cuenta?", "Salir", "Cancelar")) return;
        await Navigation.PopModalAsync();
        await _state.SignOutAsync();
    }

    private async void CloseClicked(object sender, EventArgs e) => await Navigation.PopModalAsync();
}
