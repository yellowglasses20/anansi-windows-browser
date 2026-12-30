# Anansi Windows Browser 試作品

anansi に着想を得て、Windows で使える Emacs 風ブラウザを作るための試作品です。

## 構成

- 本体: C# WinForms + WebView2
  - WebView2 は Edge の Chromium エンジンを Windows アプリに埋め込む部品です。
  - タブはバッファ風に扱い、Emacs から一覧・切り替えできるようにします。
- Emacs クライアント: `emacs/anansi-windows.el`
  - ローカル HTTP API 経由でブラウザ本体と通信します。
  - `completing-read` でタブを選ぶ、現在の URL を Org リンクとして挿入する、URL を開く、履歴を検索する、といった操作を用意しています。

## できること

- URL を開く
- 新しいタブで開く
- タブ一覧を Emacs の `completing-read` で選んで切り替える
- 現在のページのタイトルと URL を Org リンクとして挿入する
- 履歴を Emacs から検索して開く
- ブラウザ側で `M-x` 風のコマンドパレットを開く
- ヒント操作の土台として、ページ内リンクに番号を付けるスクリプトを注入する
- which-key 風のキー案内パネルを表示する
- ページ内検索を Emacs のミニバッファから操作する
- 開いているタブを Org アウトラインで表示する
- ブックマークを Org ファイルで管理する
- ダウンロード一覧を Emacs バッファで表示する

- キーボードからページをスクロールする

- ヒント番号を入力してリンクをクリックする
- 見出しへジャンプする
- 複数タブを横断検索する
- セッションをOrgファイルに保存して復元する
- クイックマークをOrgファイルで管理する
- 読書モードとページ本文をEmacsバッファに取り込む
- 入力欄をEmacsで編集する
- 閉じたタブを復元する
- 現在のURLをコピーする

- Emacsのテーマ色をブラウザUIに反映する

## 必要なもの

- Windows 10 / 11
- .NET SDK 8 以降
- Microsoft Edge WebView2 Runtime
  - Windows 11 には通常入っています。
- Emacs 29 以降を想定

## ビルドと起動

PowerShell でこのフォルダを開いて実行します。

```powershell
dotnet build
dotnet run --project src/AnansiWindowsBrowser.csproj
```

起動すると、ブラウザ本体が `http://127.0.0.1:38123/` でローカル API を待ち受けます。

## Emacs 側の設定

`emacs/anansi-windows.el` を読み込んでください。

```elisp
(load-file "C:/path/to/anansi-windows-browser/emacs/anansi-windows.el")
(global-set-key (kbd "C-c b o") #'anansi-windows-open-url)
(global-set-key (kbd "C-c b b") #'anansi-windows-switch-tab)
(global-set-key (kbd "C-c b l") #'anansi-windows-insert-org-link)
(global-set-key (kbd "C-c b h") #'anansi-windows-history)
(global-set-key (kbd "C-c b s") #'anansi-windows-search-page)
(global-set-key (kbd "C-c b t") #'anansi-windows-tab-outline)
(global-set-key (kbd "C-c b m") #'anansi-windows-open-bookmark)
(global-set-key (kbd "C-c b d") #'anansi-windows-downloads)
(global-set-key (kbd "C-c b ?") #'anansi-windows-toggle-key-guide)
(global-set-key (kbd "C-c b n") #'anansi-windows-scroll-down)
(global-set-key (kbd "C-c b p") #'anansi-windows-scroll-up)
```

## 注意

- これは試作品です。パスワード保存、拡張機能、同期、広告ブロックなどはまだありません。
- ローカル API は `127.0.0.1` のみに bind します。外部公開しないでください。
- 管理された環境で使う場合は、その環境のポリシーで自作アプリの実行や WebView2 の利用が許可されているか確認してください。

## 次にやると面白いこと

- Emacsフレーム内埋め込み版を別ブランチで実験する。Windowsのウィンドウハンドル連携、フォーカス、リサイズ追従を確認する。
