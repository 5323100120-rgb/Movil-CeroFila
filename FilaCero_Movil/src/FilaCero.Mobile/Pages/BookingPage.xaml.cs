using System.Globalization;
using FilaCero.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;

namespace FilaCero.Mobile.Pages;

// Formulario independiente de reserva.
public partial class BookingPage : ContentPage
{
    private readonly AppState _state;
    private readonly FilaCeroApi _api;
    private string? _branchId;
    private string? _selectedTime;
    private List<string> _slots = [];
    private bool _settingBranch;
    private bool _loadingSlots;
    private bool _booking;
    private int _slotRequestVersion;

    public BookingPage(AppState state, FilaCeroApi api)
    {
        InitializeComponent();
        _state = state;
        _api = api;
        _settingBranch = true;
        BookingDate.MinimumDate = DateTime.Today;
        BookingDate.MaximumDate = DateTime.Today.AddDays(60);
        BookingDate.Date = DateTime.Today;
        _settingBranch = false;
        _state.Changed += (_, _) => Draw();
        Draw();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _state.InitializeAsync();
        try
        {
            await _state.RefreshAsync(_api);
            if (_state.IsAuthenticated)
                await LoadSlotsAsync();
        }
        catch (Exception ex) { _state.SetNotice(ex.Message); }
    }

    private void Draw()
    {
        PatientContent.IsVisible = _state.IsAuthenticated;
        if (!PatientContent.IsVisible) return;

        _settingBranch = true;
        var previous = _branchId;
        BranchPicker.ItemsSource = _state.Branches.Select(b => b.Nombre).ToList();
        var index = _state.Branches.FindIndex(b => b.Id == previous);
        if (index < 0 && _state.Branches.Count > 0) index = 0;
        BranchPicker.SelectedIndex = index;
        _branchId = index >= 0 ? _state.Branches[index].Id : null;
        if (previous != _branchId)
        {
            ++_slotRequestVersion;
            _slots = [];
            _selectedTime = null;
            _loadingSlots = false;
        }
        _settingBranch = false;
        BranchDescription.Text = index >= 0
            ? $"{_state.Branches[index].Ubicacion}  ·  {_state.Branches[index].Descripcion}"
            : "Todavía no hay sucursales activas en la base de datos.";
        RenderSlots();
    }

    private void RenderSlots()
    {
        SlotsContainer.Children.Clear();
        if (_loadingSlots) SlotsInfo.Text = "Consultando disponibilidad real...";
        else SlotsInfo.Text = _slots.Count == 0 ? "No hay horarios disponibles para esa fecha." :
            $"{_slots.Count} horario(s) disponibles · Selecciona uno";
        foreach (var slot in _slots)
        {
            var isSelected = slot == _selectedTime;
            var button = new Button
            {
                Text = slot.Length >= 5 ? slot[..5] : slot,
                FontSize = 12, HeightRequest = 40, WidthRequest = 91,
                Margin = new Thickness(0, 0, 8, 8),
                BackgroundColor = isSelected ? Color.FromArgb("#087E87") : Color.FromArgb("#E8F8F7"),
                TextColor = isSelected ? Colors.White : Color.FromArgb("#087E87")
            };
            button.Clicked += (_, _) => { _selectedTime = slot; RenderSlots(); };
            SlotsContainer.Children.Add(button);
        }
        BookButton.IsEnabled = !_booking && !_loadingSlots && _state.IsAuthenticated &&
            !string.IsNullOrWhiteSpace(_branchId) && _selectedTime is { } time && _slots.Contains(time) &&
            BookingDate.Date is { } day && day.Date >= DateTime.Today;
    }

    private async void OnBranchChanged(object sender, EventArgs e)
    {
        if (_settingBranch || _state is null) return;
        _branchId = BranchPicker.SelectedIndex >= 0 && BranchPicker.SelectedIndex < _state.Branches.Count
            ? _state.Branches[BranchPicker.SelectedIndex].Id : null;
        var selected = _state.Branches.FirstOrDefault(x => x.Id == _branchId);
        BranchDescription.Text = selected is null ? "Selecciona una sucursal." : selected.Ubicacion;
        await LoadSlotsAsync();
    }

    private async void OnDateChanged(object sender, DateChangedEventArgs e) { if (!_settingBranch && _state is not null) await LoadSlotsAsync(); }

    private async Task LoadSlotsAsync()
    {
        var version = ++_slotRequestVersion;
        _slots = [];
        _selectedTime = null;
        var branchId = _branchId;
        if (string.IsNullOrWhiteSpace(branchId) || BookingDate.Date is not { } day || day.Date < DateTime.Today)
        {
            _loadingSlots = false;
            RenderSlots();
            return;
        }
        _loadingSlots = true;
        RenderSlots();
        try
        {
            var response = await _api.GetAvailabilityAsync(branchId, day);
            if (version == _slotRequestVersion)
                _slots = response.Horarios?.Where(FilaCeroApi.IsValidTime).ToList() ?? [];
        }
        catch (Exception ex)
        {
            if (version == _slotRequestVersion)
            {
                SlotsInfo.Text = ex.Message;
                _state.SetNotice(ex.Message);
            }
        }
        finally
        {
            if (version == _slotRequestVersion)
            {
                _loadingSlots = false;
                RenderSlots();
            }
        }
    }

    private async void BookClicked(object sender, EventArgs e)
    {
        var branchId = _branchId;
        var time = _selectedTime;
        if (_booking || _loadingSlots || !_state.IsAuthenticated) return;
        if (string.IsNullOrWhiteSpace(branchId) || time is null || !_slots.Contains(time) ||
            BookingDate.Date is not { } day || day.Date < DateTime.Today)
        {
            await DisplayAlert("Datos de la cita", "Selecciona una sucursal, una fecha vigente y un horario disponible.", "Aceptar");
            return;
        }
        _booking = true;
        BookButton.IsEnabled = false;
        try
        {
            var branchName = _state.Branches.FirstOrDefault(b => b.Id == branchId)?.Nombre ?? branchId;
            var token = _state.SessionToken;
            var booked = await _api.BookAsync(branchId, day, time);
            if (_state.SessionToken != token) return;
            await _state.AddBookedAppointmentAsync(new CitaDto(booked.Id, branchId, branchName,
                day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), time, "Agendada", DateTimeOffset.UtcNow, null));
            var date = day.ToString("d 'de' MMMM 'de' yyyy", CultureInfo.GetCultureInfo("es-MX"));
            await SuccessPage.ShowAsync(Navigation, "Cita confirmada",
                "Consulta tu folio y código QR en Mis citas.",
                branchName, $"{date} · {time} h", "Ir a mis citas",
                booked.CorreoAceptado == false ? "No se pudo confirmar el envío del correo." : null);
            await LoadSlotsAsync();
            (Shell.Current as MainTabsPage)?.GoTo("citas");
        }
        catch (Exception ex)
        {
            await DisplayAlert("No se pudo reservar", ex.Message, "Aceptar");
            await LoadSlotsAsync();
        }
        finally { _booking = false; RenderSlots(); }
    }

}
