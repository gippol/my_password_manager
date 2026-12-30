# PasswordManager (Avalonia UI / macOS & Windows)

> [!WARNING]
> This application is experimental. Do **not** use it as your primary or everyday application.

`my_password_manager_win` の Avalonia UI 版です。macOS / Windows で同じソースコードから動作し、暗号化 CSV フォーマットは Windows 版（WPF）と完全互換です。

## 保存場所

OS 標準のユーザーデータディレクトリに `passwords_<yyyyMMdd_HHmmss>.enc` 形式で保存されます（旧形式の `passwords_*.csv` があれば読み込み可能で、保存時に `.enc` へ移行します）。

- **macOS**: `~/Library/Application Support/PasswordManager/`
- **Windows**: `%APPDATA%\PasswordManager\`
- **Linux**: `~/.config/PasswordManager/`

画面左上のファイル名にマウスを乗せると、保存先フォルダのフルパスを確認できます。

## 暗号化仕様

### 新形式（Vault v1: `passwords_*.enc`）
- **ファイル全体暗号化**: `Site` / `Username` / `Password` / `Notes` / `UpdatedAt` を含む JSON 全体を暗号化
- **暗号アルゴリズム**: AES-256-GCM（認証付き暗号 / 12B Nonce / 16B Tag）
- **鍵導出**: PBKDF2-SHA256（600,000 iterations / ファイル単位で 1 回導出）
- **ヘッダー**: `[Magic "PMV1" (4B)] [Version (4B LE)] [Iterations (4B LE)]` を AAD として認証
- **メモリ保護**: 導出鍵・一時平文バイト列は処理後に `CryptographicOperations.ZeroMemory` で消去
- **書き込み安全性**: 一時ファイルに書き込み → `0600` 権限設定 → リネーム（アトミック保存）

### 旧形式（Windows 版互換: `passwords_*.csv` の読み込み）
- AES-256-CBC (PKCS7)
- PBKDF2-SHA256 (100,000 iterations)
- ランダム Salt (16 bytes) + IV (16 bytes) + 暗号文 を連結して Base64 化
- `Password` 列のみ暗号化し、`Site`, `Username`, `Notes` は平文

## ビルド・実行

```bash
# ビルド
dotnet build PasswordManager.csproj

# 実行
dotnet run --project PasswordManager.csproj
```

### macOS 向けパブリッシュ例

```bash
# Apple Silicon (M1/M2/M3/M4)
dotnet publish PasswordManager.csproj -c Release -r osx-arm64 --self-contained true

# Intel Mac
dotnet publish PasswordManager.csproj -c Release -r osx-x64 --self-contained true
```
