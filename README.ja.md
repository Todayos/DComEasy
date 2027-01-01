# ![DComEasy — Windows OPC DA / DCOM の設定・診断ツール](docs/assets/readme/banner-en.svg)

<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a> · <strong>日本語</strong> · <a href="https://lifangti.chat/dcomeasy/">公式サイト</a>
</p>

<p align="center">
  <img src="docs/assets/readme/badge-windows.svg" alt="Windows x86" height="28">
  <a href="docs/development/building.en.md"><img src="docs/assets/readme/badge-dotnet.svg" alt=".NET 10" height="28"></a>
  <a href="LICENSE"><img src="docs/assets/readme/badge-license.svg" alt="MIT" height="28"></a>
</p>

DComEasy は OPC DA の接続診断と DCOM の設定を行うオープンソースの Windows アプリです。権限や RPC 通信の確認、OPC サーバーの参照、タグのリアルタイム監視ができます。設定の変更内容は適用前に確認できます。

[**リリース**](https://github.com/Todayos/DComEasy/releases) · [操作ガイド（英語）](docs/usage.en.md) · [アーキテクチャ](#アーキテクチャと技術構成) · [ビルド手順（英語）](docs/development/building.en.md) · [Issue](https://github.com/Todayos/DComEasy/issues)

## 操作デモ

ローカル診断、設定テンプレート、接続テスト、トレンド表示、サンプル一覧までの操作例です。デモには模擬 OPC DA サーバーとサンプルデータを使用しています。

<p align="center">
  <img src="docs/assets/readme/quick-start-en-US.gif" alt="DComEasy の診断、OPC DA 接続テスト、監視タスクとトレンド表示" width="960">
</p>

## 主な機能

| 機能 | 内容 |
|---|---|
| <img src="docs/assets/readme/icon-diagnosis.svg" width="20" height="20" alt=""> **診断** | DCOM 権限、認証レベル、プロトコル、OPC サービスを確認し、PDF または HTML で出力します。 |
| <img src="docs/assets/readme/icon-users.svg" width="20" height="20" alt=""> **OPC ユーザー** | 既存のパスワードを変更せずにローカルアカウントを確認・作成します。 |
| <img src="docs/assets/readme/icon-settings.svg" width="20" height="20" alt=""> **設定** | 権限やプロトコルの変更をプレビューし、JSON テンプレートを複数の PC で再利用します。 |
| <img src="docs/assets/readme/icon-components.svg" width="20" height="20" alt=""> **環境修復** | OPC コンポーネント、OPCEnum サービス、オートメーション DLL を個別に修復します。 |
| <img src="docs/assets/readme/icon-connection.svg" width="20" height="20" alt=""> **接続** | TCP 135 と RPC 動的ポートの確認、ローカルファイアウォールの設定、サーバー検索、接続履歴の確認ができます。 |
| <img src="docs/assets/readme/icon-report.svg" width="20" height="20" alt=""> **監視** | ItemID でタグを検索し、品質と時刻を確認します。1～3,600 秒間隔での収集、CSV 出力、しきい値イベントの記録に対応します。 |
| <img src="docs/assets/readme/icon-language.svg" width="20" height="20" alt=""> **表示言語** | 初期表示は英語です。サイドバーから簡体字中国語に切り替えられます。 |

## インストール

x86 アプリを実行できる Windows 環境が必要です。オフラインインストーラーには .NET ランタイムが含まれます。インストーラーとアプリは管理者として実行してください。

[リリース一覧](https://github.com/Todayos/DComEasy/releases)でバージョンを選択し、インストーラーの SHA-256 をリリースノートと照合します。[ソースからビルド](#ソースからビルド)することもできます。

## クイックスタート

**ローカル診断**　**Diagnostics → Start diagnosis** で設定を変更せずに診断できます。修復する場合は **Configuration** で項目を選び、**Preview changes** で内容を確認してから **Apply** を押します。

**タグの読み取り**　接続可能な OPC DA サーバーと有効なアカウントを用意します。

1. **Configuration → OPC Credentials** で認証情報を入力し、パスワード欄で Enter を押します。
2. **Connection** でホストを指定し、サーバーを選択するか ProgID または CLSID を入力して **Test** を押します。
3. ツリーを展開し、タグの右クリックメニューから **Add to monitoring** を選びます。監視リストで **Read once** を選ぶと、値・品質・タイムスタンプを確認できます。

## オフライン利用と認証情報

インストールと実行にインターネット接続は不要です。リモート診断や接続テストには対象ホストへの通信が必要です。検証済みの認証情報は Windows 資格情報マネージャーに保存されます。接続履歴にはパスワードを記録しません。ログやレポートの共有前にホスト名、アカウント名、IP アドレス、実際の生産データを削除してください。

> **設定テンプレートは平文です。** `.dc` は JSON 形式で、既定ではユーザー名を保存し、パスワードを省略します。出力時に OPC パスワードを含めると、ファイルを読める人は誰でも確認できます。パスワードを含むファイルをコミットしたり、Issue に添付したりしないでください。

## アーキテクチャと技術構成

DComEasy は **C# 14 と .NET 10** で開発した **Windows x86** 向けの自己完結型デスクトップアプリです。画面と業務ロジックはクライアント PC 上で動作するため、Web サービスやデータベースサーバーを別途用意する必要はありません。

| レイヤーとソース | 使用技術と役割 |
|---|---|
| **デスクトップ UI**<br>[DComEasy.App](src/DComEasy.App) | Windows Forms（WinForms）で画面を構築し、`MainFormPresenter` でユーザー操作を処理します。トレンドを描画し、PDFsharp でレポートを出力します。 |
| **コアロジック**<br>[DComEasy.Core](src/DComEasy.Core) | 設定変更の計画を作成し、System.Text.Json でテンプレートを読み書きします。サンプリングの制御としきい値の判定も担当します。 |
| **Windows 連携**<br>[DComEasy.Windows](src/DComEasy.Windows) | Win32 と COM を使って DCOM 権限、資格情報、ファイアウォール規則を管理します。OPC 子プロセスとは名前付きパイプで通信します。 |

3 つのプロジェクトの連携は [CompositionRoot.cs](src/DComEasy.App/CompositionRoot.cs) で確認できます。サーバーの検索、接続テスト、サンプリングの際には、設定済みの OPC アカウントで[子プロセス](src/DComEasy.App/Program.cs)を起動します。

```mermaid
flowchart TB
    Main["WinForms メインプロセス"] -->|Windows API| OS["Windows の設定"]
    Main <-->|名前付きパイプ| Worker["OPC 子プロセス"]
    Worker <-->|COM| Local["ローカル OPC DA サーバー"]
    Worker <-->|DCOM| Remote["リモート OPC DA サーバー"]
    classDef client fill:#eaf2ff,stroke:#2563eb,color:#173c76
    classDef server fill:#e9f7ef,stroke:#32845c,color:#185236
    class Main,Worker client
    class Local,Remote server
```

## ソースからビルド

Windows に Git と .NET 10 SDK をインストールし、PowerShell で以下を実行します。

```powershell
git clone https://github.com/Todayos/DComEasy.git
Set-Location DComEasy
dotnet build DComEasy.sln -c Release
dotnet test DComEasy.sln -c Release --no-build
```

出力先は `src/DComEasy.App/bin/Release/net10.0-windows/win-x86/DComEasy.exe` です。配布用ビルドと UI テストは[ビルドとテスト（英語）](docs/development/building.en.md)を参照してください。

## ドキュメント（英語・中国語）

[操作ガイド](docs/usage.en.md) · [クライアントとサーバーの設定](docs/client-server.en.md) · [よくある質問](docs/faq.en.md) · [Windows 検証項目（中国語）](docs/testing/windows-integration-checklist.md) · [翻訳の追加（中国語）](docs/development/localization.md)

## 開発への参加

[既存の Issue を検索](https://github.com/Todayos/DComEasy/issues) · [不具合を報告](https://github.com/Todayos/DComEasy/issues/new?template=bug_report.yml) · [機能を提案](https://github.com/Todayos/DComEasy/issues/new?template=feature_request.yml)

コード、ドキュメント、翻訳の改善を歓迎します。Pull Request には変更理由と確認手順を記載してください。不具合報告には Windows と DComEasy のバージョン、再現手順、機密情報を除いたエラー内容を添えてください。脆弱性の疑いは[セキュリティポリシー](SECURITY.md#日本語)に従い非公開でご報告ください。

## 旧バージョン

旧版には各リリースに同梱された利用条件が適用されます。 DComEasy 3.0 では JSON 形式の設定テンプレートを使用します。旧版の暗号化された `.dc` ファイルは読み込めないため、設定を再作成してエクスポートしてください。

[旧リリース一覧](https://github.com/Todayos/DComEasy-Releases/releases) · [v2.1.2 リリース](https://github.com/Todayos/DComEasy-Releases/releases/tag/v2.1.2) · [DComEasy-Setup-v2.1.2.exe](https://github.com/Todayos/DComEasy-Releases/releases/download/v2.1.2/DComEasy-Setup-v2.1.2.exe) · [リリースノート（英語）](docs/releases/RELEASE_NOTES-v2.1.2.en.md) · [変更履歴](docs/releases/)

## ライセンスと第三者コンポーネント

DComEasy 独自のコードは [MIT ライセンス](LICENSE) で提供されます。第三者コンポーネントには個別の条件が適用されます。[DLL の出典](dlls/README.md)と [OPC Core Components のライセンス](redistributables/LICENSE.md)をご確認ください。`OPCDAAuto.dll` の再配布条件は未確認です。[著作権表示](dlls/OPCDAAuto.NOTICE.txt)は再配布の許諾を与えるものではありません。
