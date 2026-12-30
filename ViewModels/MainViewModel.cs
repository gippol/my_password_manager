using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using PasswordManager.Models;
using PasswordManager.Services;

namespace PasswordManager.ViewModels;

public class MainViewModel : ViewModelBase
{
    private string _passphrase;
    private readonly CsvFileService _csvService;
    private readonly Func<string, string, Task> _showMessage;
    private readonly Func<string, string, string, string, Task<bool>> _confirmAction;
    private readonly Func<Task<string?>> _pickOpenCsvFile;
    private readonly Func<Task<string?>> _pickSaveCsvFile;
    private readonly Func<string, Task> _openFolder;

    private readonly RelayCommand _addCommand;
    private readonly RelayCommand _deleteCommand;
    private readonly RelayCommand _saveCommand;
    private readonly RelayCommand _importCsvCommand;
    private readonly RelayCommand _exportCsvCommand;
    private readonly RelayCommand _openFolderCommand;

    private ObservableCollection<PasswordEntry> _entries;
    private PasswordEntry? _selectedEntry;
    private string _currentFileName = string.Empty;
    private bool _isLoading;
    private bool _isInitialized;
    private bool _hasLoadError;
    private bool _hasStructuralChanges;
    private bool _isPasswordVisible;

    public string DataDirectory => _csvService.DataDirectory;

    public bool IsPasswordVisible
    {
        get => _isPasswordVisible;
        set
        {
            if (_isPasswordVisible == value) return;
            _isPasswordVisible = value;
            OnPropertyChanged(nameof(IsPasswordVisible));
            OnPropertyChanged(nameof(PasswordChar));
        }
    }

    public char PasswordChar => _isPasswordVisible ? '\0' : '●';

    public ObservableCollection<PasswordEntry> Entries
    {
        get => _entries;
        set
        {
            if (_entries != null)
                _entries.CollectionChanged -= OnEntriesCollectionChanged;

            _entries = value;

            if (_entries != null)
                _entries.CollectionChanged += OnEntriesCollectionChanged;

            OnPropertyChanged(nameof(Entries));
            _exportCsvCommand.RaiseCanExecuteChanged();
        }
    }

    public PasswordEntry? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            _selectedEntry = value;
            OnPropertyChanged(nameof(SelectedEntry));
            _deleteCommand.RaiseCanExecuteChanged();
        }
    }

    public string CurrentFileName
    {
        get => _currentFileName;
        set { _currentFileName = value; OnPropertyChanged(nameof(CurrentFileName)); }
    }

    public bool IsLoading
    {
        get => _isLoading;
        set
        {
            if (_isLoading == value) return;
            _isLoading = value;
            OnPropertyChanged(nameof(IsLoading));
            OnPropertyChanged(nameof(CanEdit));
            RaiseAllCommandsCanExecuteChanged();
        }
    }

    public bool HasLoadError
    {
        get => _hasLoadError;
        private set
        {
            if (_hasLoadError == value) return;
            _hasLoadError = value;
            OnPropertyChanged(nameof(HasLoadError));
            OnPropertyChanged(nameof(CanEdit));
            RaiseAllCommandsCanExecuteChanged();
        }
    }

    public bool CanEdit => _isInitialized && !_hasLoadError && !_isLoading;

    public bool HasUnsavedChanges =>
        _isInitialized && !_hasLoadError && (_hasStructuralChanges || Entries.Any(e => e.IsDirty));

    public ICommand AddCommand => _addCommand;
    public ICommand DeleteCommand => _deleteCommand;
    public ICommand SaveCommand => _saveCommand;
    public ICommand ImportCsvCommand => _importCsvCommand;
    public ICommand ExportCsvCommand => _exportCsvCommand;
    public ICommand OpenFolderCommand => _openFolderCommand;

    public MainViewModel(
        string passphrase,
        Func<string, string, Task> showMessage,
        Func<string, string, string, string, Task<bool>> confirmAction,
        Func<Task<string?>> pickOpenCsvFile,
        Func<Task<string?>> pickSaveCsvFile,
        Func<string, Task> openFolder,
        CsvFileService? csvService = null)
    {
        _passphrase = passphrase;
        _showMessage = showMessage;
        _confirmAction = confirmAction;
        _pickOpenCsvFile = pickOpenCsvFile;
        _pickSaveCsvFile = pickSaveCsvFile;
        _openFolder = openFolder;
        _csvService = csvService ?? new CsvFileService(new CryptoService());

        _entries = new ObservableCollection<PasswordEntry>();
        _entries.CollectionChanged += OnEntriesCollectionChanged;

        _addCommand = new RelayCommand(ExecuteAdd, () => CanEdit);
        _deleteCommand = new RelayCommand(ExecuteDelete, () => CanEdit && SelectedEntry != null);
        _saveCommand = new RelayCommand(ExecuteSave, () => CanEdit);
        _importCsvCommand = new RelayCommand(ExecuteImportCsv, () => CanEdit);
        _exportCsvCommand = new RelayCommand(ExecuteExportCsv, () => CanEdit && Entries != null && Entries.Count > 0);
        _openFolderCommand = new RelayCommand(ExecuteOpenFolder, () => !IsLoading);
    }

    public async Task<bool> InitializeAsync()
    {
        return await LoadLatestFileAsync();
    }

    /// <summary>
    /// メモリ上に保持しているパスフレーズ・復号済みパスワードへの参照を消去する。
    /// </summary>
    public void ClearSensitiveData()
    {
        _passphrase = string.Empty;
        _isInitialized = false;
        _hasStructuralChanges = false;
        HasLoadError = false;
        SelectedEntry = null;

        foreach (var entry in Entries)
        {
            entry.Site = string.Empty;
            entry.Username = string.Empty;
            entry.Password = string.Empty;
            entry.Notes = string.Empty;
            entry.UpdatedAt = string.Empty;
            entry.IsDirty = false;
        }

        Entries.Clear();
        OnPropertyChanged(nameof(CanEdit));
        RaiseAllCommandsCanExecuteChanged();
    }

    private void RaiseAllCommandsCanExecuteChanged()
    {
        _addCommand.RaiseCanExecuteChanged();
        _deleteCommand.RaiseCanExecuteChanged();
        _saveCommand.RaiseCanExecuteChanged();
        _importCsvCommand.RaiseCanExecuteChanged();
        _exportCsvCommand.RaiseCanExecuteChanged();
        _openFolderCommand.RaiseCanExecuteChanged();
    }

    private void OnEntriesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _exportCsvCommand.RaiseCanExecuteChanged();
    }

    private async Task<bool> LoadLatestFileAsync()
    {
        var latestFile = _csvService.FindLatestFile();
        if (latestFile == null)
        {
            CurrentFileName = "（ファイルなし）";
            _isInitialized = true;
            _hasStructuralChanges = false;
            HasLoadError = false;
            OnPropertyChanged(nameof(CanEdit));
            RaiseAllCommandsCanExecuteChanged();
            return true;
        }

        IsLoading = true;
        try
        {
            var loaded = await Task.Run(() => _csvService.Load(latestFile, _passphrase));
            Entries = new ObservableCollection<PasswordEntry>(loaded);
            CurrentFileName = Path.GetFileName(latestFile);
            _isInitialized = true;
            _hasStructuralChanges = false;
            HasLoadError = false;
            return true;
        }
        catch
        {
            IsLoading = false;
            _isInitialized = false;
            _hasStructuralChanges = false;
            HasLoadError = true;
            CurrentFileName = "（読み込み失敗）";
            await _showMessage(
                "読み込みエラー",
                "ファイルの読み込みに失敗しました。パスフレーズが正しくない可能性があります。\n\nパスフレーズを再入力してください。");
            return false;
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(CanEdit));
            RaiseAllCommandsCanExecuteChanged();
        }
    }

    private void ExecuteAdd()
    {
        if (!CanEdit) return;

        var entry = new PasswordEntry
        {
            Site = string.Empty,
            Username = string.Empty,
            Password = string.Empty,
            Notes = string.Empty,
            IsDirty = true
        };
        Entries.Add(entry);
        SelectedEntry = entry;
    }

    private async void ExecuteDelete()
    {
        if (!CanEdit || SelectedEntry == null) return;

        try
        {
            var target = SelectedEntry;
            var label = string.IsNullOrWhiteSpace(target.Site)
                ? "選択中のエントリ"
                : $"「{target.Site}」";

            var confirmed = await _confirmAction(
                "削除の確認",
                $"{label}を削除しますか？\n\n※「保存」するまではファイルに反映されません。",
                "削除",
                "キャンセル");

            if (!confirmed || !CanEdit)
                return;

            if (Entries.Remove(target))
            {
                _hasStructuralChanges = true;
                if (ReferenceEquals(SelectedEntry, target))
                    SelectedEntry = null;
            }
        }
        catch (Exception ex)
        {
            await _showMessage(
                "削除エラー",
                $"削除に失敗しました:\n{ex.Message}");
        }
    }

    private async void ExecuteSave()
    {
        if (!CanEdit) return;

        IsLoading = true;
        try
        {
            var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            var dirtyEntries = Entries.Where(e => e.IsDirty).ToList();

            // 保存処理に成功した場合のみ画面上の更新日・変更フラグを確定させるため、スナップショットを渡す
            var snapshot = Entries.Select(e => new PasswordEntry
            {
                Site = e.Site,
                Username = e.Username,
                Password = e.Password,
                Notes = e.Notes,
                UpdatedAt = e.IsDirty ? now : e.UpdatedAt
            }).ToList();

            var savedPath = await Task.Run(() => _csvService.Save(snapshot, _passphrase));

            foreach (var entry in dirtyEntries)
            {
                entry.UpdatedAt = now;
                entry.IsDirty = false;
            }

            _hasStructuralChanges = false;
            CurrentFileName = Path.GetFileName(savedPath);
            await _showMessage(
                "保存完了",
                $"保存しました:\n{savedPath}");
        }
        catch (Exception ex)
        {
            await _showMessage(
                "保存エラー",
                $"保存に失敗しました:\n{ex.Message}");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async void ExecuteExportCsv()
    {
        if (!CanEdit) return;

        try
        {
            var filePath = await _pickSaveCsvFile();
            if (string.IsNullOrEmpty(filePath) || !CanEdit) return;

            IsLoading = true;
            var snapshot = Entries.ToList();
            await Task.Run(() => _csvService.ExportPlaintext(filePath, snapshot));
            await _showMessage(
                "エクスポート完了",
                "CSVファイルのエクスポートが完了しました。\n\n※このファイルにはパスワードが暗号化されずに保存されています。取り扱いには十分注意し、他のパスワードマネージャーへ読み込ませた後は速やかにファイルを削除してください。");
        }
        catch (Exception ex)
        {
            await _showMessage(
                "エクスポートエラー",
                $"エクスポートに失敗しました:\n{ex.Message}");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async void ExecuteImportCsv()
    {
        if (!CanEdit) return;

        try
        {
            var filePath = await _pickOpenCsvFile();
            if (string.IsNullOrEmpty(filePath) || !CanEdit) return;

            IsLoading = true;
            var imported = await Task.Run(() => _csvService.ImportPlaintext(filePath));
            foreach (var entry in imported)
            {
                Entries.Add(entry);
            }

            if (imported.Count > 0)
                _hasStructuralChanges = true;

            await _showMessage(
                "インポート完了",
                $"{imported.Count}件のデータをインポートしました。\n\n※インポートしたデータを保存するには、画面上の「保存」ボタンをクリックしてください。");
        }
        catch (Exception ex)
        {
            await _showMessage(
                "インポートエラー",
                $"インポートに失敗しました:\n{ex.Message}");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async void ExecuteOpenFolder()
    {
        if (IsLoading) return;

        try
        {
            var dir = _csvService.EnsureDataDirectory();
            await _openFolder(dir);
        }
        catch (Exception ex)
        {
            await _showMessage(
                "フォルダ表示エラー",
                $"保存先フォルダを開けませんでした:\n{ex.Message}");
        }
    }
}
