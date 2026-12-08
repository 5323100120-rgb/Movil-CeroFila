using System.Text;
using System.Text.RegularExpressions;
using FilaCero.Mobile.Services;

namespace FilaCero.Mobile.Pages;

public partial class RegisterPage : ContentPage
{
    private readonly AppState _state;
    private readonly FilaCeroApi _api;
    private bool _registerMode;
    private bool _busy;
    private bool _submitted;

    public RegisterPage(AppState state, FilaCeroApi api)
    {
        InitializeComponent();
        _state = state;
        _api = api;
        foreach (var entry in new[] { NameEntry, PhoneEntry, EmailEntry, PasswordEntry, ConfirmEntry })
            entry.TextChanged += (_, _) => { if (_submitted && !_busy) Validate(); };
        Draw();
    }

    private void Draw()
    {
        HeaderLabel.Text = _registerMode ? "Crea tu cuenta" : "Bienvenido de nuevo";
        SubtitleLabel.Text = _registerMode ? "Completa tus datos para comenzar a agendar citas." : "Inicia sesión para consultar tus citas.";
        RegisterFields.IsVisible = ConfirmationFields.IsVisible = _registerMode;
        RegisterModeButton.IsVisible = !_registerMode;
        LoginModeButton.IsVisible = _registerMode;
        SwitchHint.Text = _registerMode ? "¿Ya tienes una cuenta?" : "¿Todavía no tienes cuenta?";
        AuthButton.Text = _busy ? (_registerMode ? "Creando cuenta…" : "Iniciando sesión…") : (_registerMode ? "Crear cuenta" : "Iniciar sesión");
        AuthButton.IsEnabled = _state.Ready && !_busy;
        AuthSpinner.IsVisible = AuthSpinner.IsRunning = _busy;
        RegisterModeButton.IsEnabled = LoginModeButton.IsEnabled = PasswordToggle.IsEnabled = !_busy;
        foreach (var entry in new[] { NameEntry, PhoneEntry, EmailEntry, PasswordEntry, ConfirmEntry }) entry.IsEnabled = !_busy;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _state.InitializeAsync();
        Draw();
        if (_state.IsAuthenticated && Window is { } window && Application.Current is App app)
        {
            app.ShowHome(window);
            await _state.RefreshAsync(_api);
        }
    }

    private static bool Error(Label label, string? message)
    {
        label.Text = message ?? "";
        label.IsVisible = message is not null;
        return message is null;
    }

    private void ClearErrors()
    {
        _submitted = false;
        foreach (var label in new[] { NameError, PhoneError, EmailError, PasswordError, ConfirmError, FormError }) Error(label, null);
    }

    private void HidePassword()
    {
        PasswordEntry.IsPassword = ConfirmEntry.IsPassword = true;
        PasswordToggle.Text = "Ver";
    }

    public void ResetForm()
    {
        _registerMode = false;
        ClearErrors();
        NameEntry.Text = PhoneEntry.Text = EmailEntry.Text = PasswordEntry.Text = ConfirmEntry.Text = "";
        HidePassword();
        Draw();
    }

    private void ChangeMode(bool register)
    {
        if (_busy) return;
        ClearErrors();
        _registerMode = register;
        PasswordEntry.Text = ConfirmEntry.Text = "";
        HidePassword();
        Draw();
    }
    private void ShowLogin(object sender, EventArgs e) => ChangeMode(false);
    private void ShowRegistration(object sender, EventArgs e) => ChangeMode(true);
    private void TogglePassword(object sender, EventArgs e)
    {
        PasswordEntry.IsPassword = !PasswordEntry.IsPassword;
        ConfirmEntry.IsPassword = PasswordEntry.IsPassword;
        PasswordToggle.Text = PasswordEntry.IsPassword ? "Ver" : "Ocultar";
    }

    private bool Validate()
    {
        var email = (EmailEntry.Text ?? "").Trim();
        var password = PasswordEntry.Text ?? "";
        bool valid = Error(EmailError, email.Length <= 150 && Regex.IsMatch(email, @"^[^\s@]+@[^\s@.]+(?:\.[^\s@.]+)+$") ? null : "Escribe un correo electrónico válido (máximo 150 caracteres).");
        string? passwordError = string.IsNullOrWhiteSpace(password) ? "Escribe tu contraseña." : null;
        if (_registerMode)
        {
            var name = (NameEntry.Text ?? "").Trim();
            var phone = (PhoneEntry.Text ?? "").Trim();
            valid &= Error(NameError, name.Length >= 3 && name.Length <= 100 && Regex.IsMatch(name, @"^[\p{L}\p{M}]+(?:[ '\-’][\p{L}\p{M}]+)*$") ? null : "Escribe tu nombre completo, sin números ni símbolos no válidos.");
            valid &= Error(PhoneError, phone.Length == 0 || Regex.IsMatch(phone, @"^[0-9]{10}$") ? null : "El teléfono debe tener exactamente 10 dígitos.");
            if (passwordError is null && (password.Length < 8 || Encoding.UTF8.GetByteCount(password) > 72 || !password.Any(char.IsLetter) || !password.Any(char.IsDigit)))
                passwordError = "Usa al menos 8 caracteres, una letra y un número (máximo 72 bytes).";
            valid &= Error(ConfirmError, !string.IsNullOrEmpty(ConfirmEntry.Text) && password == ConfirmEntry.Text ? null : "Las contraseñas deben coincidir.");
        }
        valid &= Error(PasswordError, passwordError);
        return valid;
    }

    private async void SubmitClicked(object sender, EventArgs e)
    {
        if (_busy || !_state.Ready) return;
        _submitted = true;
        Error(FormError, null);
        if (!Validate()) return;
        _busy = true;
        Draw();
        try
        {
            var email = (EmailEntry.Text ?? "").Trim();
            var password = PasswordEntry.Text ?? "";
            if (_registerMode)
            {
                await _api.RegisterAsync((NameEntry.Text ?? "").Trim(), email, (PhoneEntry.Text ?? "").Trim(), password);
                _registerMode = false;
                ConfirmEntry.Text = "";
                Draw();
            }
            var auth = await _api.LoginAsync(email, password);
            await _state.SetSessionAsync(auth);
            await _state.RefreshAsync(_api);
            if (!_state.IsAuthenticated) throw new InvalidOperationException(_state.Notice);
            ResetForm();
            if (Window is { } window && Application.Current is App app) app.ShowHome(window);
        }
        catch (Exception ex) { Error(FormError, ex.Message); }
        finally { _busy = false; Draw(); }
    }
}
