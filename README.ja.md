![DComEasy — Windows OPC DA / DCOM の設定・診断ツール](docs/assets/readme/banner-en.svg)

<p align="center">
  <a href="README.md">简体中文</a> · <a href="README.en.md">English</a> · <strong>日本語</strong> · <a href="https://lifangti.chat/dcomeasy/">公式サイト</a> · <a href="LICENSE">MIT License</a>
</p>

<p align="center">
  <img src="docs/assets/readme/badge-windows.svg" alt="Windows x86" height="28">
  <a href="docs/development/building.en.md"><img src="docs/assets/readme/badge-dotnet.svg" alt=".NET 10" height="28"></a>
  <a href="LICENSE"><img src="docs/assets/readme/badge-license.svg" alt="MIT" height="28"></a>
</p>

**DComEasy は Windows 向けの OPC DA・DCOM 診断・設定ツールです。** サーバーが見つからない、接続が拒否される、タグの値が取得できないときに、ローカルの権限やサービス、RPC ポートを順に確認し、実際に接続して値を読み取れます。

次期バージョン **DComEasy 3.0** は `main` ブランチで開発中です。DComEasy 独自のソースコードには [MIT ライセンス](LICENSE) が適用されます。全機能を無料で利用でき、アクティベーションは不要です。インストーラーが未公開の場合は、下記の手順でソースからビルドできます。

[**Windows 版をダウンロード**](https://github.com/Todayos/DComEasy/releases/latest) · [リリース一覧](https://github.com/Todayos/DComEasy/releases) · [使い方（英語）](docs/usage.en.md) · [ビルド手順（英語）](docs/development/building.en.md)

## クイックスタート

1. **インストールと起動**　オフラインインストーラーをダウンロードし、リリースページの SHA-256 と照合します。インストーラーと DComEasy はどちらも管理者として実行します。
2. **ローカル診断**　英語表示では **Diagnostics → Start diagnosis** で設定を変更せずに診断できます。修復が必要な場合は **Configuration** で項目を選び、**Preview changes** で内容を確認してから適用します。
3. **接続テスト**　接続だけを確認する場合は手順 2 を省略できます。**Configuration → OPC Credentials** で認証情報を入力し、パスワード欄で Enter を押します。**Connection** でホストを指定し、サーバーを検索するか ProgID または CLSID を入力して接続します。
4. **値の確認**　接続先のノードを展開し、タグを右クリックして監視リストに追加します。リストから一度読み取りを実行し、値を確認します。

## 操作デモ

旧版のデモでは、模擬データを使って診断から接続、温度タグ 3 点のトレンド表示までを紹介しています。映像内のライセンス認証手順はオープンソース版では不要です。

<p align="center">
  <img src="docs/assets/readme/quick-start-en-US.gif" alt="DComEasy の診断、ネットワークの確認、接続テスト、サンプル一覧" width="960">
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
| <img src="docs/assets/readme/icon-language.svg" width="20" height="20" alt=""> **表示言語** | 簡体字中国語と英語を切り替えられます。 |

## 動作要件

x86 アプリを実行できる Windows デスクトップ環境と管理者権限が必要です。オフラインインストーラーには .NET ランタイムが含まれます。接続テストには、到達可能な OPC DA サーバーと有効な OPC アカウントが必要です。

## オフライン利用と認証情報

インストールと実行にインターネット接続は不要です。リモート診断や接続テストには対象ホストへの通信が必要です。検証済みの認証情報は Windows 資格情報マネージャーに保存されます。接続履歴にはパスワードを記録しません。ログやレポートの共有前にホスト名、アカウント名、IP アドレス、実際の生産データを削除してください。

> **3.0 への移行時** は、新版で設定を再作成し、テンプレートを改めてエクスポートしてください。旧版で暗号化した `.dc` ファイルは 3.0 にインポートできません。

> **設定テンプレートは平文です。** `.dc` は JSON 形式で、既定ではユーザー名を保存し、パスワードを省略します。出力時に OPC パスワードを含めると、ファイルを読める人は誰でも確認できます。パスワードを含むファイルをコミットしたり、Issue に添付したりしないでください。

## ソースからビルド

Windows に .NET 10 SDK をインストールし、リポジトリのルートで PowerShell を開いて実行します。

```powershell
dotnet build DComEasy.sln -c Release
dotnet test DComEasy.sln -c Release --no-build
```

出力先は `src/DComEasy.App/bin/Release/net10.0-windows/win-x86/` です。配布用ビルドと UI テストは[ビルドとテスト（英語）](docs/development/building.en.md)を参照してください。

## ドキュメント（英語・中国語）

[操作ガイド](docs/usage.en.md) · [クライアントとサーバーの設定](docs/client-server.en.md) · [よくある質問](docs/faq.en.md) · [Windows 検証項目（中国語）](docs/testing/windows-integration-checklist.md) · [翻訳の追加（中国語）](docs/development/localization.md)

## 開発への参加

[既存の Issue を検索](https://github.com/Todayos/DComEasy/issues) · [不具合を報告](https://github.com/Todayos/DComEasy/issues/new?template=bug_report.yml) · [機能を提案](https://github.com/Todayos/DComEasy/issues/new?template=feature_request.yml)

コード、ドキュメント、翻訳の改善を歓迎します。Pull Request には変更理由と確認手順を記載してください。不具合報告には Windows と DComEasy のバージョン、再現手順、機密情報を除いたエラー内容を添えてください。脆弱性の疑いは[セキュリティポリシー](SECURITY.md#日本語)に従い非公開でご報告ください。

## ライセンスと第三者コンポーネント

DComEasy 独自のコードは [MIT ライセンス](LICENSE) で提供されます。第三者コンポーネントには個別の条件が適用されます。[DLL の出典](dlls/README.md)と [OPC Core Components のライセンス](redistributables/LICENSE.md)をご確認ください。`OPCDAAuto.dll` の再配布条件は未確認です。[著作権表示](dlls/OPCDAAuto.NOTICE.txt)は再配布の許諾を与えるものではありません。

## 旧バージョン

旧版には各リリースに同梱された利用条件が適用されます。

[旧リリース一覧](https://github.com/Todayos/DComEasy-Releases/releases) · [v2.1.2 リリース](https://github.com/Todayos/DComEasy-Releases/releases/tag/v2.1.2) · [DComEasy-Setup-v2.1.2.exe](https://github.com/Todayos/DComEasy-Releases/releases/download/v2.1.2/DComEasy-Setup-v2.1.2.exe) · [リリースノート（英語）](docs/releases/RELEASE_NOTES-v2.1.2.en.md) · [変更履歴](docs/releases/)
