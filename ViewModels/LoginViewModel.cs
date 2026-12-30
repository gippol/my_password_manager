using System;
using System.Windows.Input;

namespace PasswordManager.ViewModels;

public class LoginViewModel : ViewModelBase
{
    private string _passphrase = string.Empty;
    private string _confirmPassphrase = string.Empty;
    private string _validationMessage = string.Empty;
    private readonly RelayCommand _okCommand;

    public bool IsFirstRun { get; }
    public string StatusMessage { get; }
    public bool HasStatusMessage => !string.IsNullOrEmpty(StatusMessage);

    public string HeaderText => IsFirstRun
        ? "初回設定: パスフレーズを設定してください"
        : "パスフレーズを入力してください";

    public string Passphrase
    {
        get => _passphrase;
        set
        {
            if (_passphrase == value) return;
            _passphrase = value;
            OnPropertyChanged(nameof(Passphrase));
            UpdateValidation();
        }
    }

    public string ConfirmPassphrase
    {
        get => _confirmPassphrase;
        set
        {
            if (_confirmPassphrase == value) return;
            _confirmPassphrase = value;
            OnPropertyChanged(nameof(ConfirmPassphrase));
            UpdateValidation();
        }
    }

    public string ValidationMessage
    {
        get => _validationMessage;
        private set
        {
            if (_validationMessage == value) return;
            _validationMessage = value;
            OnPropertyChanged(nameof(ValidationMessage));
            OnPropertyChanged(nameof(HasValidationMessage));
        }
    }

    public bool HasValidationMessage => !string.IsNullOrEmpty(_validationMessage);

    public ICommand OkCommand => _okCommand;
    public ICommand CancelCommand { get; }

    public bool? DialogResult { get; private set; }

    public event EventHandler<bool>? CloseRequested;

    public LoginViewModel(bool isFirstRun = false, string? statusMessage = null)
    {
        IsFirstRun = isFirstRun;
        StatusMessage = statusMessage ?? string.Empty;
        _okCommand = new RelayCommand(ExecuteOk, CanExecuteOk);
        CancelCommand = new RelayCommand(ExecuteCancel);
    }

    private bool CanExecuteOk()
    {
        if (string.IsNullOrEmpty(_passphrase))
            return false;

        if (IsFirstRun && _passphrase != _confirmPassphrase)
            return false;

        return true;
    }

    private void UpdateValidation()
    {
        if (IsFirstRun && !string.IsNullOrEmpty(_confirmPassphrase) && _passphrase != _confirmPassphrase)
        {
            ValidationMessage = "パスフレーズが一致しません。";
        }
        else
        {
            ValidationMessage = string.Empty;
        }

        _okCommand.RaiseCanExecuteChanged();
    }

    private void ExecuteOk()
    {
        DialogResult = true;
        CloseRequested?.Invoke(this, true);
    }

    private void ExecuteCancel()
    {
        DialogResult = false;
        CloseRequested?.Invoke(this, false);
    }
}
