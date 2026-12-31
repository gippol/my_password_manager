using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using PasswordManager.Views;

namespace PasswordManager;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        if (OperatingSystem.IsMacOS())
        {
            // Hiragino Sans は上部のレディングが大きく hhea の descent が小さいため、
            // 下部グリフ（_ や g/p/q/y）のクリップを防ぎつつ上下中央揃えを改善する
            var macTextBlockStyle = new Style(x => x.OfType<TextBlock>());
            macTextBlockStyle.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(0, 0, 0, 3)));
            Styles.Add(macTextBlockStyle);

            var macButtonStyle = new Style(x => x.OfType<Button>());
            macButtonStyle.Setters.Add(new Setter(Button.PaddingProperty, new Thickness(12, 1, 12, 3)));
            Styles.Add(macButtonStyle);
        }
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
