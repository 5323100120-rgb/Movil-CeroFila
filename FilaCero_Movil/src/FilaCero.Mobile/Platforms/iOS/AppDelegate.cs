using Foundation;
using UIKit;
using UserNotifications;
namespace FilaCero.Mobile;
[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    private readonly ReminderNotificationDelegate _notificationDelegate = new();

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        var launched = base.FinishedLaunching(application, launchOptions);
        UNUserNotificationCenter.Current.Delegate = _notificationDelegate;
        return launched;
    }

    private sealed class ReminderNotificationDelegate : UNUserNotificationCenterDelegate
    {
        public override void WillPresentNotification(UNUserNotificationCenter center, UNNotification notification,
            Action<UNNotificationPresentationOptions> completionHandler)
        {
            completionHandler(UNNotificationPresentationOptions.Banner |
                UNNotificationPresentationOptions.List | UNNotificationPresentationOptions.Sound);
        }
    }
}
