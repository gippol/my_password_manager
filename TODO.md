# TODO（改善タスク）

[README.md](README.md) のパスワードマネージャー（Avalonia UI 版）に対するセキュリティレビュー・アプリ全体レビュー結果のタスク一覧です。

## 優先度: 高

- [x] **認証付き暗号（AES-256-GCM）への移行**（`Services/CryptoService.cs`）
  - Vault v1（`PMV1` ヘッダー + AAD 認証付き `AES-256-GCM`）へ移行完了。
  - 旧 Windows 版 CSV（`passwords_*.csv`）の読み込み互換性は維持し、保存時に `.enc` へ自動移行。
- [x] **ファイル全体の暗号化**（`Services/CsvFileService.cs`）
  - `Site` / `Username` / `Notes` / `UpdatedAt` / `Password` を含む JSON ペイロード全体を 1 つの暗号ファイル（`passwords_*.enc`）として保存。
- [x] **読み込み失敗時の誤保存防止**（`ViewModels/MainViewModel.cs`, `Views/MainWindow.axaml.cs`, `App.axaml.cs`）
  - 読み込み失敗時は `HasLoadError` / `CanEdit` により保存・編集系コマンドおよび `DataGrid` をすべて無効化。
  - エラーダイアログ表示後に自動でログイン画面へ戻り、パスフレーズを再入力できるようにした。
- [x] **CSV エクスポート／インポートの列ズレ修正**（`Services/CsvFileService.cs`）
  - `ImportPlaintext` で 1 行目のヘッダー名（`Title,URL,Username,Password,Notes` / `Site,Username,Password,Notes` / 日本語ヘッダー等）を自動判定して列マッピングするよう修正。
  - 既知ヘッダーが無い場合は従来の 4 列形式へフォールバック。
- [x] **処理中（`IsLoading`）の操作ガード強化**（`Views/MainWindow.axaml`, `ViewModels/MainViewModel.cs`）
  - ローディングオーバーレイを `Grid` 最前面の `Grid.Row="0" Grid.RowSpan="3"` に配置し、ヘッダー・フッター含め画面全体のクリックをブロック。
  - 全コマンドの `CanExecute` と実行先頭でも `!IsLoading` / `CanEdit` をチェックするよう強化。

## 優先度: 中

- [x] **KDF（PBKDF2）の反復回数・鍵導出単位の見直し**（`Services/CryptoService.cs`）
  - Vault v1 では **ファイル単位で 1 回だけ** PBKDF2-SHA256 `600,000` 回（OWASP 推奨）で鍵導出し、使用後に `ZeroMemory` で消去。
  - 反復回数はヘッダーに保存し AAD として認証。
- [x] **macOS / Linux のファイル・ディレクトリ権限を制限**（`Services/CsvFileService.cs`）
  - 保存ディレクトリを `0700`、保存ファイルを `0600`（所有者のみ読み書き可）に設定する（`File.SetUnixFileMode` 等）。
- [x] **平文エクスポート作成時のパーミッション TOCTOU 解消とフォルダ権限統一**（`Services/CsvFileService.cs`, `ViewModels/MainViewModel.cs`）
  - `FileStreamOptions.UnixCreateMode` を使ってファイル作成の瞬間から `0600` にし、既存上書き時も `0600` を保証。
  - `EnsureDataDirectory()` に統一し、保存時・フォルダ表示時のいずれでも `0700` を確実に適用。
- [x] **未保存変更の確認ダイアログ・削除確認の追加**（`Views/ConfirmDialog.axaml`, `Views/MainWindow.axaml.cs`, `ViewModels/MainViewModel.cs`）
  - 編集・追加・削除・インポートの未保存変更がある状態でウィンドウを閉じる際に確認ダイアログを表示。
  - 「削除」ボタン押下時にも確認ダイアログを表示。
- [x] **`async void` コマンドの例外ガード徹底**（`ViewModels/MainViewModel.cs`）
  - `ExecuteDelete` / `ExecuteSave` / `ExecuteExportCsv` / `ExecuteImportCsv` / `ExecuteOpenFolder` のピッカー・確認ダイアログ呼び出しも含めて `try-catch` でガード。
- [x] **ファイル探索・保存名の衝突対策**（`Services/CsvFileService.cs`）
  - 正規のタイムスタンプ命名（`passwords_yyyyMMdd_HHmmss(?:_\d{2})?.enc/.csv`）のみを対象に探索し、同一秒保存時は `_01`〜`_99` 連番と一意な一時ファイル名で衝突を防止。
- [x] **過去ファイルの残存対策**（`Services/CsvFileService.cs`）
  - 一時ファイル書き込み → リネーム（アトミック保存）に加え、保存成功後に直近 5 世代の `.enc` のみを残して古い世代を自動削除する世代管理を実装。
- [x] **パスワード欄のマスク表示**（`Views/MainWindow.axaml`）
  - 一覧では通常 `••••••••` で伏せ字表示にし、フッターの「パスワードを表示」チェックボックスで切り替え可能にした。
- [x] **一定時間無操作での自動ロック検討**（`Views/MainWindow.axaml.cs`, `ViewModels/MainViewModel.cs`, `Views/LoginWindow.axaml`, `App.axaml.cs`）
  - 5 分間無操作でメモリ上のパスフレーズ・復号済みデータをクリア（未保存変更はセキュリティ優先で破棄）し、ログイン画面へ自動復帰する機能を実装。

## 優先度: 低

- [x] **初回パスフレーズの確認入力（2回入力）**（`Views/LoginWindow.axaml`）
  - 保存ファイルが存在しない初回作成時に、打ち間違いを防ぐ。
- [x] **CSV 処理の堅牢化**（`Services/CsvFileService.cs`）
  - `EscapeCsv` に `\r` の判定を追加する。
  - フィールド内改行（`Notes` 等）を含む CSV を正しく読み込めるパーサーにする。
  - `ExportPlaintext` は他ツールへのインポート時にパスワード値が壊れるのを防ぐため、値の自動書き換え（`'` 付与など）は意図的に見送り。
- [ ] **使い勝手（UX）の向上**（`Views/MainWindow.axaml`, `ViewModels/MainViewModel.cs`, `App.axaml`）
  - パスワード／ユーザー名のクリップボードコピーボタン（＋一定時間後の自動クリア）の追加。
  - サイト名・ユーザー名等での検索・絞り込み機能。
  - macOS 向けショートカットキー（`Cmd+S` 保存、`Cmd+N` 追加など）対応。
  - `DataGrid` でセル編集中のまま「保存」を押した際の値確定確認。
  - `RequestedThemeVariant="Default"` による macOS ダークモード追従の検討。
- [ ] **`README.md` の互換性説明を現状に合わせて修正**（`README.md`）
  - 「Windows 版と完全互換」となっている箇所を「旧 `.csv` の読み込み互換あり（保存は Vault v1 `.enc`）」に修正する。
- [ ] **単体テストプロジェクトの追加**（`Services/CryptoService.cs`, `Services/CsvFileService.cs`）
  - Vault v1 の暗号化／復号・改ざん検知・レガシー CSV 互換・CSV パースの自動テストを追加する。
- [ ] **プロジェクト・コードの細かい整理**（`PasswordManager.csproj`, `Services/CryptoService.cs`）
  - 不要な `<BuiltInComInteropSupport>true</BuiltInComInteropSupport>` の見直し。
  - 未使用のレガシー `CryptoService.Encrypt` の扱い整理（互換テスト用に残すか削除するか）。
- [ ] **依存パッケージ警告 `NU1903` の解消**（`PasswordManager.csproj`）
  - Avalonia 11.2.7 が推移的に参照する `Tmds.DBus.Protocol 0.20.0`（Linux D-Bus 用）の警告を、Avalonia 等の更新で解消する。

---

## 進め方のメモ

1. **Windows 版との互換性を壊さずすぐできる項目**
   - macOS / Linux の `0700` / `0600` 権限設定
   - パスワード欄のマスク表示
   - 初回パスフレーズの確認入力
   - CSV `\r` 対応・パーサー改善
2. **新フォーマット（Win/Mac 共通で刷新推奨）**
   - ファイル全体（JSON）＋ PBKDF2-SHA256 `600,000` 回（または Argon2id）＋ AES-256-GCM
