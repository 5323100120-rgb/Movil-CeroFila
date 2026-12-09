using System.Text.RegularExpressions;
using FilaCero.Mobile.Services;
using QRCoder;

namespace FilaCero.Mobile.Pages;

public partial class FolioPage : ContentPage
{
    private readonly AppState _state;
    private readonly FilaCeroApi _api;
    private string? _renderedFolio;
    private bool _changingPicker;
    private bool _downloading;
    private CitaDto? CurrentFolio => _state.FolioAppointments.FirstOrDefault(a => a.Id == _state.SelectedAppointmentId)
        ?? _state.FolioAppointments.FirstOrDefault();

    public FolioPage(AppState state, FilaCeroApi api)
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
        _changingPicker = true;
        var folios = _state.FolioAppointments.ToList();
        var selected = CurrentFolio;
        FolioPicker.ItemsSource = folios.Select(a => a.Folio + " · " + a.SucursalNombre).ToList();
        FolioPicker.SelectedIndex = folios.FindIndex(a => a.Id == selected?.Id);
        _changingPicker = false;
        FolioCard.IsVisible = selected is not null ;
        EmptyLabel.IsVisible = selected is null;
        if (selected is null)
        {
            EmptyLabel.Text = "Todavía no tienes citas asociadas a tu cuenta. Agenda una para generar tu folio.";
            FolioEntry.Text = "";
            QrImage.Source = null;
            _renderedFolio = null;
            return;
        }
        FolioEntry.Text = selected.Folio;
        CodeLabel.Text = selected.Folio;
        StatusLabel.Text = selected.EstadoRegistro;
        BranchLabel.Text = selected.SucursalNombre;
        DateLabel.Text = selected.FechaBonita + " · " + selected.HoraCorta + " h";
        CancelledWarning.IsVisible = selected.IsCancelled;
        if (_renderedFolio != selected.Folio)
        {
            // Mismo contenido que la PWA: QR del texto "FC-XXXXXXXX" (no contiene PII).
            using var generator = new QRCodeGenerator();
            using var code = generator.CreateQrCode(selected.Folio, QRCodeGenerator.ECCLevel.M);
            byte[] png = new PngByteQRCode(code).GetGraphic(10);
            QrImage.Source = ImageSource.FromStream(() => new MemoryStream(png));
            _renderedFolio = selected.Folio;
        }
    }

    private void SearchClicked(object sender, EventArgs e)
    {
        var query = (FolioEntry.Text ?? "").Trim().ToUpperInvariant();
        if (!Regex.IsMatch(query, @"^FC-[0-9A-F]{8}$"))
        {
            FolioCard.IsVisible = false;
            EmptyLabel.IsVisible = true;
            EmptyLabel.Text = "Escribe un folio con el formato FC-82D6C0D9.";
            return;
        }
        var appointment = _state.FolioAppointments.FirstOrDefault(a => a.Folio == query);
        if (appointment is null)
        {
            FolioCard.IsVisible = false;
            EmptyLabel.IsVisible = true;
            EmptyLabel.Text = "No se encontró este folio entre tus citas. No es posible consultar citas de otras cuentas.";
            return;
        }
        _state.SelectAppointment(appointment.Id);
        Draw();
    }

    private void FolioPickerChanged(object sender, EventArgs e)
    {
        if (_changingPicker) return;
        int index = FolioPicker.SelectedIndex;
        var folios = _state.FolioAppointments;
        if (index >= 0 && index < folios.Count)
            _state.SelectAppointment(folios[index].Id);
    }
    private async void DownloadClicked(object sender, EventArgs e)
    {
        var selected = CurrentFolio;
        if (_downloading || !_state.IsAuthenticated || selected is null || !FolioCard.IsVisible) return;
        if (selected.IsCancelled)
        {
            await DisplayAlert("Cita cancelada", "No puedes descargar un comprobante de una cita cancelada.", "Aceptar");
            return;
        }
        _downloading = true;
        DownloadButton.IsEnabled = FolioPicker.IsEnabled = FolioEntry.IsEnabled = SearchButton.IsEnabled = false;
        DownloadButton.Text = "Preparando imagen…";
        DownloadProgress.IsVisible = DownloadSpinner.IsRunning = true;
        try
        {
            if (await FolioImage.SaveAsync(selected.Folio))
                await SuccessPage.ShowAsync(Navigation, "Código QR guardado",
                    "Encuentra tu comprobante en la galería, en el álbum FilaCero.",
                    "Folio del comprobante", selected.Folio, "Listo");
        }
        catch (Exception ex) { await DisplayAlert("No se pudo guardar", ex.Message, "Aceptar"); }
        finally
        {
            _downloading = false;
            DownloadProgress.IsVisible = DownloadSpinner.IsRunning = false;
            DownloadButton.Text = "Descargar QR y folio (PNG)";
            DownloadButton.IsEnabled = FolioPicker.IsEnabled = FolioEntry.IsEnabled = SearchButton.IsEnabled = true;
        }
    }
    protected override bool OnBackButtonPressed() => _downloading || base.OnBackButtonPressed();

    private async void OpenAppointments(object sender, EventArgs e)
    {
        if (_downloading) return;
        if (Navigation.NavigationStack.Count > 1) await Navigation.PopAsync();
    }
}
