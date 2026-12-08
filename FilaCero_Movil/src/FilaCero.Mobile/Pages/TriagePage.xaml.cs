using FilaCero.Mobile.Services;

namespace FilaCero.Mobile.Pages;

public partial class TriagePage : ContentPage
{
    private readonly AppState _state;
    private readonly FilaCeroApi _api;
    private List<CitaDto> _eligible = [];
    private bool _selecting;
    private bool _saving;
    private Guid? _lastFormId;

    public TriagePage(AppState state, FilaCeroApi api)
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
        if (_state.IsAuthenticated )
        {
            try { await _state.RefreshAppointmentsAsync(_api); }
            catch (Exception ex) { _state.SetNotice(ex.Message); }
        }
        Draw();
    }

    private void Draw()
    {
        _selecting = true;
        _eligible = _state.Appointments.Where(a => a.SePuedeCancelar).ToList();
        AppointmentPicker.ItemsSource = _eligible.Select(a => $"{a.Folio} · {a.FechaBonita}").ToList();
        var currentIndex = _eligible.FindIndex(a => a.Id == _state.SelectedAppointmentId);
        if (currentIndex < 0 && _eligible.Count > 0) currentIndex = 0;
        AppointmentPicker.SelectedIndex = currentIndex;
        _selecting = false;
        var selected = currentIndex >= 0 ? _eligible[currentIndex] : null;
        SendButton.IsEnabled = !_saving && selected is not null && _state.IsAuthenticated;
        TriageResult.Text = selected is null ? "Primero agenda una cita activa." :
            selected.Triaje is null ? "Cuestionario pendiente para esta cita." :
            selected.Triaje.Revisado ? "Cuestionario recibido y revisado por personal autorizado." :
            "Cuestionario guardado; pendiente de revisión por personal autorizado.";
        if (selected?.Id != _lastFormId)
        {
            _lastFormId = selected?.Id;
            FillForm(selected?.Triaje);
        }
    }

    private void FillForm(TriajeDto? t)
    {
        ChestPain.IsToggled = t?.DolorPecho ?? false;
        Breathing.IsToggled = t?.DificultadRespiratoria ?? false;
        Unconscious.IsToggled = t?.Inconsciente ?? false;
        Fever.IsToggled = t?.Fiebre ?? false;
        SeverePain.IsToggled = t?.DolorIntenso ?? false;
        Dizziness.IsToggled = t?.Mareo ?? false;
        Systolic.Text = t?.PresionSistolica?.ToString() ?? "";
        Diastolic.Text = t?.PresionDiastolica?.ToString() ?? "";
        Description.Text = t?.Descripcion ?? "";
    }

    private void AppointmentChanged(object sender, EventArgs e)
    {
        if (_selecting) return;
        var index = AppointmentPicker.SelectedIndex;
        if (index >= 0 && index < _eligible.Count)
            _state.SelectAppointment(_eligible[index].Id);
    }

    private static int? ParsePressure(string? value, int minimum, int maximum, string name)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!int.TryParse(value, out var pressure) || pressure < minimum || pressure > maximum)
            throw new ArgumentException($"{name} debe estar entre {minimum} y {maximum}.");
        return pressure;
    }

    private async void SaveClicked(object sender, EventArgs e)
    {
        if (_saving || !_state.IsAuthenticated) return;
        var index = AppointmentPicker.SelectedIndex;
        if (index < 0 || index >= _eligible.Count || !_eligible[index].SePuedeCancelar)
        {
            await DisplayAlert("Triaje", "Selecciona una cita activa.", "Aceptar");
            return;
        }
        var appointment = _eligible[index];
        var id = appointment.Id;
        _saving = true;
        SendButton.IsEnabled = false;
        try
        {
            var description = Description.Text?.Trim();
            var request = new TriajeRequest(
                ChestPain.IsToggled, Breathing.IsToggled, Unconscious.IsToggled,
                Fever.IsToggled, SeverePain.IsToggled, Dizziness.IsToggled,
                ParsePressure(Systolic.Text, 40, 300, "Presión sistólica"),
                ParsePressure(Diastolic.Text, 20, 200, "Presión diastólica"),
                string.IsNullOrEmpty(description) ? null : description);
            if (request.Descripcion?.Length > 400)
                throw new ArgumentException("La descripción no debe exceder 400 caracteres.");
            await _api.SaveTriageAsync(id, request);
            await _state.RefreshAppointmentsAsync(_api);
            _state.SelectAppointment(id);
            await SuccessPage.ShowAsync(Navigation, "Cuestionario de triaje guardado",
                "Tus respuestas se enviaron para revisión médica.",
                "Folio de la cita", appointment.Folio, "Listo");
        }
        catch (Exception ex) { await DisplayAlert("Triaje", ex.Message, "Aceptar"); }
        finally { _saving = false; Draw(); }
    }
    private void OpenAppointments(object sender, EventArgs e) => (Shell.Current as MainTabsPage)?.GoTo("citas");
}
