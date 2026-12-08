namespace FilaCero.Mobile.Pages;

internal partial class SuccessPage : ContentPage
{
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private SuccessPage(string title, string message, string detailHeading, string detail,
                        string buttonText, string? notice)
    {
        InitializeComponent();
        Title = Heading.Text = title;
        Message.Text = message;
        DetailHeading.Text = detailHeading;
        Detail.Text = detail;
        ContinueButton.Text = buttonText;
        Notice.Text = notice;
        Notice.IsVisible = !string.IsNullOrEmpty(notice);
    }

    public static async Task ShowAsync(INavigation navigation, string title, string message,
                                       string detailHeading, string detail, string buttonText,
                                       string? notice = null)
    {
        var page = new SuccessPage(title, message, detailHeading, detail, buttonText, notice);
        await navigation.PushModalAsync(page);
        await page._closed.Task;
    }

    private void ContinueClicked(object? sender, EventArgs e) => Close();

    protected override bool OnBackButtonPressed()
    {
        Close();
        return true;
    }

    private async void Close()
    {
        if (!ContinueButton.IsEnabled) return;
        ContinueButton.IsEnabled = false;
        try
        {
            await Navigation.PopModalAsync();
            _closed.TrySetResult();
        }
        catch (InvalidOperationException)
        {
            if (!Navigation.ModalStack.Contains(this))
                _closed.TrySetResult();
            else
                await DisplayAlertAsync("Confirmación", "Vuelve a intentar cerrar este mensaje.", "Aceptar");
        }
        finally
        {
            ContinueButton.IsEnabled = true;
        }
    }
}
