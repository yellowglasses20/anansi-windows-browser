# Anansi Windows Browser Prototype

A prototype Emacs-inspired browser for Windows, inspired by anansi.

## Architecture

- Browser: C# WinForms + WebView2
  - WebView2 embeds the Edge Chromium engine in a Windows app.
  - Tabs are treated like buffers and can be listed and switched from Emacs.
- Emacs client: `emacs/anansi-windows.el`
  - Talks to the browser through a local HTTP API.
  - Provides commands to switch tabs with `completing-read`, insert the current page as an Org link, open URLs, and search history.

## Features

- Open a URL
- Open a URL in a new tab
- Switch tabs from Emacs with `completing-read`
- Insert the current page title and URL as an Org link
- Search browser history from Emacs and open a result
- Inject numbered hints over links and controls in the current page
- Show a which-key style key guide panel
- Search within the current page from the Emacs minibuffer
- Show open tabs as an Org outline
- Manage bookmarks in an Org file
- Show downloads in an Emacs buffer

- Scroll the page from the keyboard

- Click links by entering hint numbers
- Jump to headings
- Search across open tabs
- Save and restore sessions in an Org file
- Manage quickmarks in an Org file
- Show readable text and full page text in Emacs buffers
- Edit focused input fields in Emacs
- Restore closed tabs
- Copy the current URL

- Apply Emacs theme colors to the browser UI

## Requirements

- Windows 10 / 11
- .NET SDK 8 or later
- Microsoft Edge WebView2 Runtime
  - Usually included with Windows 11.
- Emacs 29 or later is assumed

## Build and Run

Open this folder in PowerShell and run:

```powershell
dotnet build
dotnet run --project src/AnansiWindowsBrowser.csproj
```

When started, the browser listens for the local API at `http://127.0.0.1:38123/`.

## Emacs Setup

Load `emacs/anansi-windows.el`.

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

## Notes

- This is a prototype. Password storage, extensions, sync, and ad blocking are not implemented yet.
- The local API binds only to `127.0.0.1`. Do not expose it externally.
- If you use this in a managed environment, check whether running custom apps and using WebView2 are allowed by that environment's policy.

## Ideas for Next Steps

- Experiment with an Emacs-frame embedded version on a separate branch. Check Windows window-handle integration, focus handling, and resize tracking.
