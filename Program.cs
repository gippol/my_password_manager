using System;
using Avalonia;
using Avalonia.Media;

namespace PasswordManager;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

        if (OperatingSystem.IsMacOS())
        {
            // macOS のデフォルトフォント (Helvetica) から日本語 (Hiragino Sans) へフォールバックすると
            // 英数字と日本語のベースラインが大きくズレるため、統一されたメトリクスの Hiragino Sans を既定にする
            builder = builder.With(new FontManagerOptions
            {
                DefaultFamilyName = "Hiragino Sans"
            });
        }

        return builder;
    }
}
