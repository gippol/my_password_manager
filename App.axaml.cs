using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using PasswordManager.Views;

namespace PasswordManager;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            ShowLoginWindow(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void ShowLoginWindow(
        IClassicDesktopStyleApplicationLifetime desktop,
        string? statusMessage = null)
    {
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var loginWindow = new LoginWindow(statusMessage);
        loginWindow.Closed += (_, _) =>
        {
            if (loginWindow.IsAccepted && !string.IsNullOrEmpty(loginWindow.Passphrase))
            {
                ShowMainWindow(desktop, loginWindow.Passphrase);
            }
            else
            {
                desktop.Shutdown();
            }
        };

        desktop.MainWindow = loginWindow;
        loginWindow.Show();
    }

    private static void ShowMainWindow(IClassicDesktopStyleApplicationLifetime desktop, string passphrase)
    {
        var mainWindow = new MainWindow(passphrase);
        mainWindow.ReloginRequested += (_, statusMessage) =>
        {
            ShowLoginWindow(desktop, statusMessage);
            mainWindow.Close();
        };

        desktop.MainWindow = mainWindow;
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        mainWindow.Show();
    }
}
