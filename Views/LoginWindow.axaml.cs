using Avalonia.Controls;
using PasswordManager.Services;
using PasswordManager.ViewModels;

namespace PasswordManager.Views;

public partial class LoginWindow : Window
{
    private readonly LoginViewModel _vm;

    public string Passphrase => _vm.Passphrase;
    public bool IsAccepted { get; private set; }

    public LoginWindow() : this(null)
    {
    }

    public LoginWindow(string? statusMessage)
    {
        InitializeComponent();

        var isFirstRun = new CsvFileService(new CryptoService()).FindLatestFile() == null;
        _vm = new LoginViewModel(isFirstRun, statusMessage);
        DataContext = _vm;

        _vm.CloseRequested += (_, success) =>
        {
            IsAccepted = success;
            Close();
        };

        Opened += (_, _) => PassphraseBox.Focus();
    }
}
