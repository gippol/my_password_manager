using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PasswordManager.Models;

namespace PasswordManager.Services;

public class CsvFileService
{
    public const int DefaultMaxVaultGenerations = 5;

    private static readonly Regex VaultFileNameRegex = new(
        @"^passwords_\d{8}_\d{6}(?:_\d{2})?\.enc$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex LegacyCsvFileNameRegex = new(
        @"^passwords_\d{8}_\d{6}(?:_\d{2})?\.csv$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly CryptoService _crypto;
    private readonly int _maxVaultGenerations;

    private sealed class VaultEntryDto
    {
        public string Site { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public string UpdatedAt { get; set; } = string.Empty;
    }

    public string DataDirectory { get; }

    public CsvFileService(
        CryptoService crypto,
        string? dataDirectory = null,
        int maxVaultGenerations = DefaultMaxVaultGenerations)
    {
        _crypto = crypto;
        DataDirectory = dataDirectory ?? GetDefaultDataDirectory();
        _maxVaultGenerations = maxVaultGenerations;
    }

    /// <summary>
    /// OS標準のユーザーデータディレクトリを返す。
    /// macOS: ~/Library/Application Support/PasswordManager
    /// Windows: %APPDATA%\PasswordManager
    /// Linux: ~/.config/PasswordManager
    /// </summary>
    public static string GetDefaultDataDirectory()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(baseDir, "PasswordManager");
    }

    /// <summary>
    /// データディレクトリが存在することを保証し、非 Windows 環境では 0700 権限を設定する。
    /// </summary>
    public string EnsureDataDirectory()
    {
        Directory.CreateDirectory(DataDirectory);
        RestrictDirectoryPermissions(DataDirectory);
        return DataDirectory;
    }

    public string? FindLatestFile()
    {
        if (!Directory.Exists(DataDirectory))
            return null;

        // 正規タイムスタンプ命名の .enc を優先し、無ければ旧形式（.csv）へフォールバック
        var vaultFile = Directory.GetFiles(DataDirectory, "passwords_*.enc")
            .Where(f => VaultFileNameRegex.IsMatch(Path.GetFileName(f)))
            .OrderByDescending(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

        if (vaultFile != null)
            return vaultFile;

        return Directory.GetFiles(DataDirectory, "passwords_*.csv")
            .Where(f => LegacyCsvFileNameRegex.IsMatch(Path.GetFileName(f)))
            .OrderByDescending(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    public List<PasswordEntry> Load(string filePath, string passphrase)
    {
        if (filePath.EndsWith(".enc", StringComparison.OrdinalIgnoreCase))
            return LoadVault(filePath, passphrase);

        return LoadLegacyCsv(filePath, passphrase);
    }

    private List<PasswordEntry> LoadVault(string filePath, string passphrase)
    {
        var vaultBytes = File.ReadAllBytes(filePath);
        var plainBytes = _crypto.DecryptVault(vaultBytes, passphrase);
        try
        {
            var items = JsonSerializer.Deserialize<List<VaultEntryDto>>(plainBytes)
                        ?? new List<VaultEntryDto>();

            return items.Select(item => new PasswordEntry
            {
                Site = item.Site,
                Username = item.Username,
                Password = item.Password,
                Notes = item.Notes,
                UpdatedAt = item.UpdatedAt,
                IsDirty = false
            }).ToList();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainBytes);
        }
    }

    private List<PasswordEntry> LoadLegacyCsv(string filePath, string passphrase)
    {
        var content = File.ReadAllText(filePath, Encoding.UTF8);
        var records = ParseCsvRecords(content);

        return records.Skip(1)
            .Where(fields => fields.Count >= 4)
            .AsParallel()
            .AsOrdered()
            .Select(fields => new PasswordEntry
            {
                Site = fields[0],
                Username = fields[1],
                Password = string.IsNullOrEmpty(fields[2])
                    ? string.Empty
                    : _crypto.Decrypt(fields[2], passphrase),
                Notes = fields[3],
                UpdatedAt = fields.Count > 4 ? fields[4] : string.Empty,
                IsDirty = false
            })
            .ToList();
    }

    public string Save(IEnumerable<PasswordEntry> entries, string passphrase)
    {
        EnsureDataDirectory();

        var filePath = GenerateUniqueVaultFilePath();
        var tempPath = $"{filePath}.{Guid.NewGuid():N}.tmp";

        var payload = entries.Select(e => new VaultEntryDto
        {
            Site = e.Site,
            Username = e.Username,
            Password = e.Password,
            Notes = e.Notes,
            UpdatedAt = e.UpdatedAt
        }).ToList();

        var plainBytes = JsonSerializer.SerializeToUtf8Bytes(payload);
        byte[] vaultBytes;
        try
        {
            vaultBytes = _crypto.EncryptVault(plainBytes, passphrase);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainBytes);
        }

        try
        {
            WriteAllBytesRestricted(tempPath, vaultBytes);
            File.Move(tempPath, filePath, overwrite: true);
        }
        catch
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
            throw;
        }

        PruneOldVaultFiles();
        return filePath;
    }

    private string GenerateUniqueVaultFilePath()
    {
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var candidate = Path.Combine(DataDirectory, $"passwords_{timestamp}.enc");
        if (!File.Exists(candidate))
            return candidate;

        for (int suffix = 1; suffix <= 99; suffix++)
        {
            var numbered = Path.Combine(DataDirectory, $"passwords_{timestamp}_{suffix:D2}.enc");
            if (!File.Exists(numbered))
                return numbered;
        }

        return candidate;
    }

    private void PruneOldVaultFiles()
    {
        if (_maxVaultGenerations <= 0 || !Directory.Exists(DataDirectory))
            return;

        var oldVaultFiles = Directory.GetFiles(DataDirectory, "passwords_*.enc")
            .Where(f => VaultFileNameRegex.IsMatch(Path.GetFileName(f)))
            .OrderByDescending(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
            .Skip(_maxVaultGenerations);

        foreach (var oldFile in oldVaultFiles)
        {
            try
            {
                File.Delete(oldFile);
            }
            catch
            {
                // 古い世代の削除失敗で保存成功を覆さない
            }
        }
    }

    public void ExportPlaintext(string filePath, IEnumerable<PasswordEntry> entries)
    {
        var list = entries.ToList();

        var lines = list
            .Select(e =>
                $"{EscapeCsv(e.Site)}," +
                $"{EscapeCsv(e.Site)}," + // URL
                $"{EscapeCsv(e.Username)}," +
                $"{EscapeCsv(e.Password)}," +
                $"{EscapeCsv(e.Notes)}")
            .ToList();

        var sb = new StringBuilder();
        sb.AppendLine("Title,URL,Username,Password,Notes");
        foreach (var line in lines)
            sb.AppendLine(line);

        WriteAllTextRestricted(filePath, sb.ToString());
    }

    public List<PasswordEntry> ImportPlaintext(string filePath)
    {
        var content = File.ReadAllText(filePath, Encoding.UTF8);
        var records = ParseCsvRecords(content);
        if (records.Count <= 1)
            return new List<PasswordEntry>();

        var header = records[0]
            .Select(h => h.Trim().TrimStart('\uFEFF').ToLowerInvariant())
            .ToList();

        int titleIndex = FindHeaderIndex(header, "site", "title", "name", "サイト");
        int urlIndex = FindHeaderIndex(header, "url");
        int usernameIndex = FindHeaderIndex(header, "username", "user", "login", "email", "ユーザー名", "ユーザ名");
        int passwordIndex = FindHeaderIndex(header, "password", "pass", "パスワード");
        int notesIndex = FindHeaderIndex(header, "notes", "note", "memo", "comment", "extra", "備考", "メモ");

        bool hasRecognizedHeader = usernameIndex >= 0 || passwordIndex >= 0 || titleIndex >= 0 || urlIndex >= 0 || notesIndex >= 0;

        if (!hasRecognizedHeader)
        {
            // 既知のヘッダー名が見つからない場合は従来の4列形式（Site, Username, Password, Notes）として読み込む
            titleIndex = 0;
            usernameIndex = 1;
            passwordIndex = 2;
            notesIndex = 3;
        }

        return records.Skip(1)
            .Select(fields =>
            {
                var site = GetField(fields, titleIndex);
                if (string.IsNullOrEmpty(site))
                    site = GetField(fields, urlIndex);

                return new PasswordEntry
                {
                    Site = site,
                    Username = GetField(fields, usernameIndex),
                    Password = GetField(fields, passwordIndex),
                    Notes = GetField(fields, notesIndex),
                    IsDirty = true
                };
            })
            .ToList();
    }

    private static int FindHeaderIndex(List<string> headers, params string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            var idx = headers.IndexOf(candidate);
            if (idx >= 0)
                return idx;
        }

        return -1;
    }

    private static string GetField(List<string> fields, int index)
    {
        return index >= 0 && index < fields.Count ? fields[index] : string.Empty;
    }

    private static void WriteAllBytesRestricted(string filePath, byte[] bytes)
    {
        var options = CreateRestrictedWriteOptions();
        using (var fs = new FileStream(filePath, options))
        {
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush(flushToDisk: true);
        }

        // 既存ファイル上書き時にも確実に 0600 にする
        RestrictFilePermissions(filePath);
    }

    private static void WriteAllTextRestricted(string filePath, string content)
    {
        var options = CreateRestrictedWriteOptions();
        using (var fs = new FileStream(filePath, options))
        using (var writer = new StreamWriter(fs, Encoding.UTF8))
        {
            writer.Write(content);
            writer.Flush();
            fs.Flush(flushToDisk: true);
        }

        // 既存ファイル上書き時にも確実に 0600 にする
        RestrictFilePermissions(filePath);
    }

    private static FileStreamOptions CreateRestrictedWriteOptions()
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.Create,
            Access = FileAccess.Write,
            Share = FileShare.None
        };

        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        return options;
    }

    private static void RestrictDirectoryPermissions(string directoryPath)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                directoryPath,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static void RestrictFilePermissions(string filePath)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                filePath,
                UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private static string EscapeCsv(string? field)
    {
        if (field == null) return string.Empty;
        if (field.Contains(',') || field.Contains('"') || field.Contains('\n') || field.Contains('\r'))
            return $"\"{field.Replace("\"", "\"\"")}\"";
        return field;
    }

    private static List<List<string>> ParseCsvRecords(string content)
    {
        var records = new List<List<string>>();
        var currentRecord = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;
        bool hasFieldContent = false;
        int i = 0;

        while (i < content.Length)
        {
            char c = content[i];

            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        field.Append('"');
                        i += 2;
                    }
                    else
                    {
                        inQuotes = false;
                        i++;
                    }
                }
                else
                {
                    field.Append(c);
                    i++;
                }
            }
            else
            {
                if (c == '"')
                {
                    inQuotes = true;
                    hasFieldContent = true;
                    i++;
                }
                else if (c == ',')
                {
                    currentRecord.Add(field.ToString());
                    field.Clear();
                    hasFieldContent = true;
                    i++;
                }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < content.Length && content[i + 1] == '\n')
                        i++;
                    i++;

                    if (hasFieldContent || field.Length > 0 || currentRecord.Count > 0)
                    {
                        currentRecord.Add(field.ToString());
                        field.Clear();
                        if (currentRecord.Any(f => !string.IsNullOrWhiteSpace(f)))
                            records.Add(currentRecord);
                        currentRecord = new List<string>();
                        hasFieldContent = false;
                    }
                }
                else
                {
                    field.Append(c);
                    hasFieldContent = true;
                    i++;
                }
            }
        }

        if (hasFieldContent || field.Length > 0 || currentRecord.Count > 0)
        {
            currentRecord.Add(field.ToString());
            if (currentRecord.Any(f => !string.IsNullOrWhiteSpace(f)))
                records.Add(currentRecord);
        }

        return records;
    }
}
