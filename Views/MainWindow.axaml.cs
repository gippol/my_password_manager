using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using PasswordManager.ViewModels;

namespace PasswordManager.Views;

public partial class MainWindow : Window
{
    private static readonly TimeSpan InactivityTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan InactivityCheckInterval = TimeSpan.FromSeconds(5);

    private readonly MainViewModel _vm;
    private readonly DispatcherTimer _inactivityTimer;

    private DateTime _lastActivityUtc = DateTime.UtcNow;
    private bool _isClosed;
    private bool _allowCloseWithoutPrompt;
    private bool _isClosingPromptOpen;
    private bool _isFilePickerOpen;
    private bool _pendingAutoLock;
    private bool _autoLockTriggered;

    /// <summary>
    /// 読み込み失敗または無操作自動ロックによりログイン画面へ戻る際に発火する。
    /// 引数はログイン画面に表示する任意のステータスメッセージ（null の場合は非表示）。
    /// </summary>
    public event EventHandler<string?>? ReloginRequested;

    public MainWindow() : this(string.Empty)
    {
    }

    public MainWindow(string passphrase)
    {
        InitializeComponent();

        _vm = new MainViewModel(
            passphrase,
            ShowMessageAsync,
            ConfirmAsync,
            PickOpenCsvFileAsync,
            PickSaveCsvFileAsync,
            OpenFolderAsync);

        _vm.PropertyChanged += OnViewModelPropertyChanged;
        DataContext = _vm;

        _inactivityTimer = new DispatcherTimer
        {
            Interval = InactivityCheckInterval
        };
        _inactivityTimer.Tick += OnInactivityCheck;

        // DataGrid 等の子コントロールがイベントを消費しても確実に操作を検知するため Tunnel で購読する
        AddHandler(InputElement.KeyDownEvent, OnUserActivity, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(InputElement.TextInputEvent, OnUserActivity, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(InputElement.PointerPressedEvent, OnUserActivity, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(InputElement.PointerMovedEvent, OnUserActivity, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(InputElement.PointerWheelChangedEvent, OnUserActivity, RoutingStrategies.Tunnel, handledEventsToo: true);

        Closing += OnWindowClosing;
        Closed += (_, _) =>
        {
            _isClosed = true;
            _inactivityTimer.Stop();
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
            _vm.ClearSensitiveData();
        };

        Opened += async (_, _) =>
        {
            _lastActivityUtc = DateTime.UtcNow;
            var loaded = await _vm.InitializeAsync();
            if (!loaded && !_isClosed && !_autoLockTriggered)
            {
                _allowCloseWithoutPrompt = true;
                ReloginRequested?.Invoke(this, null);
                return;
            }

            if (!_isClosed && !_autoLockTriggered)
            {
                _lastActivityUtc = DateTime.UtcNow;
                _inactivityTimer.Start();
            }
        };
    }

    private void OnUserActivity(object? sender, RoutedEventArgs e)
    {
        _lastActivityUtc = DateTime.UtcNow;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsLoading) && !_vm.IsLoading && _pendingAutoLock)
        {
            _pendingAutoLock = false;
            TriggerAutoLock();
        }
    }

    private void OnInactivityCheck(object? sender, EventArgs e)
    {
        if (_isClosed || _autoLockTriggered)
            return;

        if (DateTime.UtcNow - _lastActivityUtc < InactivityTimeout)
            return;

        // 読み込み・保存処理中や OS ファイルピッカー表示中は完了を待ってからロックする
        if (_vm.IsLoading || _isFilePickerOpen)
        {
            _pendingAutoLock = true;
            return;
        }

        TriggerAutoLock();
    }

    private void TriggerAutoLock()
    {
        if (_isClosed || _autoLockTriggered)
            return;

        _autoLockTriggered = true;
        _inactivityTimer.Stop();
        _vm.ClearSensitiveData();
        _allowCloseWithoutPrompt = true;

        // 確認ダイアログ等が開いていれば先に閉じる
        foreach (var owned in OwnedWindows.ToList())
        {
            owned.Close();
        }

        ReloginRequested?.Invoke(this, "5分間操作がなかったため、自動ロックしました。");
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowCloseWithoutPrompt || !_vm.HasUnsavedChanges)
            return;

        e.Cancel = true;

        if (_isClosingPromptOpen)
            return;

        _isClosingPromptOpen = true;
        try
        {
            var discardAndClose = await ConfirmAsync(
                "未保存の変更があります",
                "保存されていない変更があります。保存せずに閉じますか？",
                "保存せずに閉じる",
                "キャンセル");

            if (discardAndClose && !_isClosed && !_autoLockTriggered)
            {
                _allowCloseWithoutPrompt = true;
                Close();
            }
        }
        finally
        {
            _isClosingPromptOpen = false;
        }
    }

    private async Task ShowMessageAsync(string title, string message)
    {
        if (_isClosed || _autoLockTriggered) return;
        _lastActivityUtc = DateTime.UtcNow;
        var dialog = new MessageDialog(title, message);
        await dialog.ShowDialog(this);
        _lastActivityUtc = DateTime.UtcNow;
    }

    private async Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText)
    {
        if (_isClosed || _autoLockTriggered) return false;
        _lastActivityUtc = DateTime.UtcNow;
        var dialog = new ConfirmDialog(title, message, confirmText, cancelText);
        var result = await dialog.ShowDialog<bool>(this);
        _lastActivityUtc = DateTime.UtcNow;
        return result;
    }

    private async Task<string?> PickOpenCsvFileAsync()
    {
        _isFilePickerOpen = true;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "CSVファイルのインポート",
                AllowMultiple = false,
                FileTypeFilter = new List<FilePickerFileType>
                {
                    new("CSVファイル") { Patterns = new[] { "*.csv" } }
                }
            });

            var file = files.FirstOrDefault();
            return file?.TryGetLocalPath();
        }
        finally
        {
            _isFilePickerOpen = false;
            if (_pendingAutoLock)
            {
                _pendingAutoLock = false;
                TriggerAutoLock();
            }
            else
            {
                _lastActivityUtc = DateTime.UtcNow;
            }
        }
    }

    private async Task<string?> PickSaveCsvFileAsync()
    {
        _isFilePickerOpen = true;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "CSVファイルのエクスポート",
                SuggestedFileName = "passwords_export.csv",
                DefaultExtension = "csv",
                FileTypeChoices = new List<FilePickerFileType>
                {
                    new("CSVファイル") { Patterns = new[] { "*.csv" } }
                }
            });

            return file?.TryGetLocalPath();
        }
        finally
        {
            _isFilePickerOpen = false;
            if (_pendingAutoLock)
            {
                _pendingAutoLock = false;
                TriggerAutoLock();
            }
            else
            {
                _lastActivityUtc = DateTime.UtcNow;
            }
        }
    }

    private async Task OpenFolderAsync(string path)
    {
        _lastActivityUtc = DateTime.UtcNow;

        var fullPath = Path.GetFullPath(path);

        if (OperatingSystem.IsMacOS())
        {
            // Avalonia 11.2.x の Launcher.LaunchDirectoryInfoAsync は macOS で
            // スペースを含むパス（例: ~/Library/Application Support/...）を分割してしまうため、
            // ArgumentList を使って open コマンドへ直接渡す
            var startInfo = new ProcessStartInfo
            {
                FileName = "/usr/bin/open",
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add(fullPath);

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Finder を起動できませんでした。");

            var stderr = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            if (process.ExitCode != 0)
            {
                var detail = string.IsNullOrWhiteSpace(stderr)
                    ? $"終了コード: {process.ExitCode}"
                    : stderr.Trim();
                throw new InvalidOperationException(detail);
            }

            return;
        }

        var launched = await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(fullPath));
        if (!launched)
        {
            throw new InvalidOperationException("OS のファイルマネージャーを起動できませんでした。");
        }
    }
}
