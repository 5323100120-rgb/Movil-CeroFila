using FilaCero.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;

namespace FilaCero.Mobile.Pages;

// Se conserva TicketPage para no renombrar archivos existentes; ahora corresponde a "Citas".
public partial class TicketPage : ContentPage
{
    private readonly AppState _state;
    private readonly FilaCeroApi _api;
    public TicketPage(AppState state, FilaCeroApi api)
    {
        InitializeComponent();
        _state = state;
        _api = api;
        _state.Changed += (_, _) => Draw();
        Draw();
    }
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        Draw();
        try { await _state.RefreshAppointmentsAsync(_api); }
        catch (Exception ex) { _state.SetNotice(ex.Message); }
    }
    private List<CitaDto> Active => _state.Appointments.Where(a => a.EsActiva).OrderBy(a => a.Fecha).ThenBy(a => a.Hora).ToList();
    private void Draw()
    {
        PatientContent.IsVisible = _state.IsAuthenticated;
        AppointmentsCountLabel.Text = $"{Active.Count} cita(s) activas";
        RenderAppointments();
    }
    private void OpenBooking(object sender, EventArgs e) => (Shell.Current as MainTabsPage)?.GoTo("agendar");
    private static Label Muted(string text) => new() { Text = text, FontSize = 12, TextColor = Color.FromArgb("#52677B") };
    private static Label Strong(string text, double size = 15) => new()
    {
        Text = text, FontSize = size, FontAttributes = FontAttributes.Bold,
        TextColor = Color.FromArgb("#122B42")
    };

    private void RenderAppointments()
    {
        AppointmentsContainer.Children.Clear();
        if (Active.Count == 0)
        {
            AppointmentsContainer.Children.Add(Muted("No tienes citas activas. Usa Agendar cita para reservar."));
            return;
        }

        foreach (var cita in Active)
        {
            var content = new VerticalStackLayout { Spacing = 8 };
            var heading = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            heading.Add(Strong(cita.Folio, 17), 0, 0);
            var status = new Label
            {
                Text = cita.EstadoRegistro == "EnProceso" ? "En proceso" : cita.EstadoRegistro,
                FontSize = 11, FontAttributes = FontAttributes.Bold, HorizontalOptions = LayoutOptions.End,
                TextColor = cita.EstadoRegistro == "Cancelada" ? Color.FromArgb("#C64952") : Color.FromArgb("#087E87")
            };
            heading.Add(status, 1, 0);
            content.Children.Add(heading);
            content.Children.Add(Strong(cita.SucursalNombre, 14));
            content.Children.Add(Muted($"{cita.FechaBonita} · {cita.HoraCorta} h"));
            if (cita.Triaje is not null) content.Children.Add(Muted("✓ Cuestionario de triaje guardado"));

            var actions = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
            var folio = new Button { Text = "Ver folio QR", Style = (Style)Application.Current!.Resources["OutlineButton"], FontSize = 12, HeightRequest = 42 };
            folio.Clicked += async (_, _) =>
            {
                _state.SelectAppointment(cita.Id);
                if (Shell.Current is MainTabsPage tabs) await tabs.OpenFolioAsync();
            };
            actions.Add(folio, 0, 0);
            var triage = new Button { Text = "Triaje", Style = (Style)Application.Current!.Resources["GhostButton"], FontSize = 12, HeightRequest = 42 };
            triage.Clicked += (_, _) =>
            {
                _state.SelectAppointment(cita.Id);
                (Shell.Current as MainTabsPage)?.GoTo("triaje");
            };
            actions.Add(triage, 1, 0);
            content.Children.Add(actions);
            if (cita.SePuedeCancelar)
            {
                var cancel = new Button { Text = "Cancelar esta cita", Style = (Style)Application.Current!.Resources["DangerButton"], HeightRequest = 40 };
                cancel.Clicked += async (_, _) => await CancelAsync(cita);
                content.Children.Add(cancel);
            }
            AppointmentsContainer.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#F9FBFD"),
                Stroke = Color.FromArgb("#E6EDF3"),
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(14), Content = content
            });
        }
    }

    private async Task CancelAsync(CitaDto appointment)
    {
        if (!await DisplayAlert("Cancelar cita", "¿Seguro que deseas cancelar? El horario quedará libre.", "Cancelar cita", "Conservar")) return;
        var id = appointment.Id;
        try
        {
            await _api.CancelAsync(id);
            await _state.RefreshAppointmentsAsync(_api);
            await SuccessPage.ShowAsync(Navigation, "Cita cancelada",
                "El horario de tu cita quedó disponible.",
                "Folio de la cita cancelada", appointment.Folio, "Listo");
        }
        catch (ApiException ex) when (ex.StatusCode == 404 ||
            ((ex.StatusCode == 400 || ex.StatusCode == 409) &&
             ex.Message.Contains("No existe una cita agendada tuya", StringComparison.OrdinalIgnoreCase)))
        {
            await _state.RemoveUnavailableAppointmentAsync(id);
            try { await _state.RefreshAppointmentsAsync(_api); }
            catch (Exception refreshError) { _state.SetNotice(refreshError.Message); }
            await DisplayAlert("Cita no disponible", "La cita ya no está disponible para cancelar. Se retiró de tu lista durante esta sesión.", "Aceptar");
        }
        catch (Exception ex) { await DisplayAlert("No se pudo cancelar", ex.Message, "Aceptar"); }
    }

    private async void RefreshClicked(object sender, EventArgs e)
    {
        try { await _state.RefreshAppointmentsAsync(_api); }
        catch (Exception ex) { await DisplayAlert("Actualizar", ex.Message, "Aceptar"); }
    }
}
