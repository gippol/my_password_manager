using System.ComponentModel;

namespace PasswordManager.Models;

public class PasswordEntry : INotifyPropertyChanged
{
    private string _site = string.Empty;
    private string _username = string.Empty;
    private string _password = string.Empty;
    private string _notes = string.Empty;
    private string _updatedAt = string.Empty;

    public bool IsDirty { get; set; }

    public string Site
    {
        get => _site;
        set
        {
            if (_site == value) return;
            _site = value;
            IsDirty = true;
            OnPropertyChanged(nameof(Site));
        }
    }

    public string Username
    {
        get => _username;
        set
        {
            if (_username == value) return;
            _username = value;
            IsDirty = true;
            OnPropertyChanged(nameof(Username));
        }
    }

    public string Password
    {
        get => _password;
        set
        {
            if (_password == value) return;
            _password = value;
            IsDirty = true;
            OnPropertyChanged(nameof(Password));
        }
    }

    public string Notes
    {
        get => _notes;
        set
        {
            if (_notes == value) return;
            _notes = value;
            IsDirty = true;
            OnPropertyChanged(nameof(Notes));
        }
    }

    public string UpdatedAt
    {
        get => _updatedAt;
        set
        {
            if (_updatedAt == value) return;
            _updatedAt = value;
            OnPropertyChanged(nameof(UpdatedAt));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
