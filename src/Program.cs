using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.WinForms;

namespace AnansiWindowsBrowser;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class BrowserTab
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public WebView2 View { get; init; } = new() { Dock = DockStyle.Fill };
    public string Title { get; set; } = "New Tab";
    public string Url { get; set; } = "about:blank";
}

internal sealed record HistoryItem(string Title, string Url, DateTimeOffset VisitedAt);
internal sealed record DownloadItem(string FileName, string Url, string State, long BytesReceived, long TotalBytes, DateTimeOffset UpdatedAt);

internal sealed class MainForm : Form
{
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly TextBox _address = new() { Dock = DockStyle.Fill };
    private readonly List<BrowserTab> _browserTabs = [];
    private readonly List<HistoryItem> _history = [];
    private readonly List<DownloadItem> _downloads = [];
    private readonly List<HistoryItem> _closedTabs = [];
    private readonly HttpListener _listener = new();
    private readonly Panel _keyGuide = new()
    {
        Dock = DockStyle.Bottom,
        Height = 118,
        Visible = false,
        BackColor = Color.FromArgb(32, 32, 32),
        ForeColor = Color.White,
        Padding = new Padding(12)
    };

    public MainForm()
    {
        Text = "Anansi Windows Browser";
        Width = 1280;
        Height = 860;

        var top = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 42,
            ColumnCount = 4,
            RowCount = 1
        };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));

        var back = new Button { Text = "Back", Dock = DockStyle.Fill };
        back.Click += (_, _) => CurrentTab()?.View.CoreWebView2?.GoBack();

        var go = new Button { Text = "Go", Dock = DockStyle.Fill };
        go.Click += (_, _) => NavigateCurrent(_address.Text);

        var newTab = new Button { Text = "New Tab", Dock = DockStyle.Fill };
        newTab.Click += async (_, _) => await AddTabAsync("https://example.org/");

        _address.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                NavigateCurrent(_address.Text);
                e.SuppressKeyPress = true;
            }
        };

        top.Controls.Add(back, 0, 0);
        top.Controls.Add(_address, 1, 0);
        top.Controls.Add(go, 2, 0);
        top.Controls.Add(newTab, 3, 0);

        var guide = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Color.White,
            Font = new Font("Consolas", 11),
            Text = "C-c b o  open URL      C-c b b  switch tab    C-c b l  insert Org link\n" +
                   "C-c b h  history       C-c b s  page search   C-c b t  tab outline\n" +
                   "C-c b m  bookmarks     C-c b d  downloads     C-c b ?  this guide"
        };
        _keyGuide.Controls.Add(guide);

        Controls.Add(_tabs);
        Controls.Add(_keyGuide);
        Controls.Add(top);

        _tabs.SelectedIndexChanged += (_, _) => SyncAddress();
        Load += async (_, _) =>
        {
            await AddTabAsync("https://example.org/");
            StartApiServer();
        };
        FormClosed += (_, _) => _listener.Stop();
    }

    private BrowserTab? CurrentTab()
    {
        if (_tabs.SelectedIndex < 0 || _tabs.SelectedIndex >= _browserTabs.Count)
        {
            return null;
        }

        return _browserTabs[_tabs.SelectedIndex];
    }

    private async Task<BrowserTab> AddTabAsync(string url)
    {
        var tab = new BrowserTab();
        var page = new TabPage("New Tab");
        page.Controls.Add(tab.View);
        _browserTabs.Add(tab);
        _tabs.TabPages.Add(page);
        _tabs.SelectedTab = page;

        await tab.View.EnsureCoreWebView2Async();
        tab.View.CoreWebView2.DocumentTitleChanged += (_, _) =>
        {
            tab.Title = tab.View.CoreWebView2.DocumentTitle;
            page.Text = Shorten(tab.Title, 28);
            RecordHistory(tab);
        };
        tab.View.CoreWebView2.SourceChanged += (_, _) =>
        {
            tab.Url = tab.View.Source?.ToString() ?? "about:blank";
            SyncAddress();
            RecordHistory(tab);
        };
        tab.View.CoreWebView2.NewWindowRequested += async (_, e) =>
        {
            e.Handled = true;
            await AddTabAsync(e.Uri);
        };
        tab.View.CoreWebView2.DownloadStarting += (_, e) =>
        {
            var item = new DownloadItem(
                Path.GetFileName(e.ResultFilePath),
                e.DownloadOperation.Uri,
                "started",
                0,
                (long)(e.DownloadOperation.TotalBytesToReceive ?? 0),
                DateTimeOffset.Now);
            UpsertDownload(item);
            e.DownloadOperation.BytesReceivedChanged += (_, _) =>
            {
                UpsertDownload(item with
                {
                    State = "downloading",
                    BytesReceived = (long)e.DownloadOperation.BytesReceived,
                    TotalBytes = (long)(e.DownloadOperation.TotalBytesToReceive ?? 0),
                    UpdatedAt = DateTimeOffset.Now
                });
            };
            e.DownloadOperation.StateChanged += (_, _) =>
            {
                UpsertDownload(item with
                {
                    State = e.DownloadOperation.State.ToString().ToLowerInvariant(),
                    BytesReceived = (long)e.DownloadOperation.BytesReceived,
                    TotalBytes = (long)(e.DownloadOperation.TotalBytesToReceive ?? 0),
                    UpdatedAt = DateTimeOffset.Now
                });
            };
        };

        Navigate(tab, url);
        return tab;
    }

    private void NavigateCurrent(string input)
    {
        var tab = CurrentTab();
        if (tab is not null)
        {
            Navigate(tab, input);
        }
    }

    private static void Navigate(BrowserTab tab, string input)
    {
        var url = NormalizeUrl(input);
        tab.Url = url;
        tab.View.Source = new Uri(url);
    }

    private static string NormalizeUrl(string input)
    {
        var text = input.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return "about:blank";
        }

        if (Uri.TryCreate(text, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == "about"))
        {
            return text;
        }

        if (!text.Contains(' ') && text.Contains('.'))
        {
            return "https://" + text;
        }

        return "https://www.google.com/search?q=" + Uri.EscapeDataString(text);
    }

    private void SyncAddress()
    {
        var tab = CurrentTab();
        if (tab is not null)
        {
            _address.Text = tab.Url;
        }
    }

    private void RecordHistory(BrowserTab tab)
    {
        if (string.IsNullOrWhiteSpace(tab.Url) || tab.Url == "about:blank")
        {
            return;
        }

        _history.RemoveAll(item => item.Url == tab.Url);
        _history.Insert(0, new HistoryItem(tab.Title, tab.Url, DateTimeOffset.Now));
        if (_history.Count > 500)
        {
            _history.RemoveRange(500, _history.Count - 500);
        }
    }

    private static string Shorten(string text, int max)
    {
        return text.Length <= max ? text : text[..(max - 1)] + "…";
    }

    private void StartApiServer()
    {
        _listener.Prefixes.Add("http://127.0.0.1:38123/");
        _listener.Start();
        _ = Task.Run(async () =>
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch
                {
                    break;
                }

                _ = Task.Run(() => HandleApi(context));
            }
        });
    }

    private void HandleApi(HttpListenerContext context)
    {
        try
        {
            var path = context.Request.Url?.AbsolutePath ?? "/";
            var query = context.Request.QueryString;

            object result = path switch
            {
                "/tabs" => InvokeOnUi(() => _browserTabs.Select((tab, index) => new
                {
                    index,
                    id = tab.Id,
                    title = tab.Title,
                    url = tab.Url,
                    active = index == _tabs.SelectedIndex
                }).ToArray()),
                "/open" => InvokeOnUi(() =>
                {
                    var url = query["url"] ?? "about:blank";
                    _ = AddTabAsync(url);
                    return new { ok = true, url = NormalizeUrl(url) };
                }),
                "/switch" => InvokeOnUi(() =>
                {
                    var index = int.TryParse(query["index"], out var parsed) ? parsed : -1;
                    if (index >= 0 && index < _tabs.TabPages.Count)
                    {
                        _tabs.SelectedIndex = index;
                    }
                    return new { ok = true, index = _tabs.SelectedIndex };
                }),
                "/current" => InvokeOnUi(() =>
                {
                    var tab = CurrentTab();
                    return new { title = tab?.Title ?? "", url = tab?.Url ?? "" };
                }),
                "/history" => _history.Take(200).ToArray(),
                "/hints" => InvokeOnUi(() =>
                {
                    _ = InjectHintsAsync();
                    return new { ok = true };
                }),
                "/key-guide" => InvokeOnUi(() =>
                {
                    _keyGuide.Visible = !_keyGuide.Visible;
                    return new { ok = true, visible = _keyGuide.Visible };
                }),
                "/search" => InvokeOnUi(() =>
                {
                    var text = query["q"] ?? "";
                    _ = SearchPageAsync(text);
                    return new { ok = true, q = text };
                }),
                "/search-next" => InvokeOnUi(() =>
                {
                    _ = SearchNextAsync();
                    return new { ok = true };
                }),
                "/downloads" => _downloads.Take(200).ToArray(),
                "/scroll" => InvokeOnUi(() =>
                {
                    var amount = int.TryParse(query["amount"], out var parsed) ? parsed : 600;
                    _ = ScrollPageAsync(amount);
                    return new { ok = true, amount };
                }),
                "/hint-click" => InvokeOnUi(() =>
                {
                    var number = int.TryParse(query["number"], out var parsed) ? parsed : 0;
                    _ = ClickHintAsync(number);
                    return new { ok = true, number };
                }),
                "/headings" => InvokeOnUi(() => GetHeadingsAsync().GetAwaiter().GetResult()),
                "/jump-heading" => InvokeOnUi(() =>
                {
                    var index = int.TryParse(query["index"], out var parsed) ? parsed : 0;
                    _ = JumpHeadingAsync(index);
                    return new { ok = true, index };
                }),
                "/search-tabs" => InvokeOnUi(() => SearchTabsAsync(query["q"] ?? "").GetAwaiter().GetResult()),
                "/session" => InvokeOnUi(() => _browserTabs.Select(tab => new { title = tab.Title, url = tab.Url }).ToArray()),
                "/restore-session" => InvokeOnUi(() =>
                {
                    var urls = (query["urls"] ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    foreach (var url in urls) _ = AddTabAsync(url);
                    return new { ok = true, count = urls.Length };
                }),
                "/readable" => InvokeOnUi(() => GetReadableAsync().GetAwaiter().GetResult()),
                "/page-text" => InvokeOnUi(() => GetPageTextAsync().GetAwaiter().GetResult()),
                "/focused-input" => InvokeOnUi(() => GetFocusedInputAsync().GetAwaiter().GetResult()),
                "/set-focused-input" => InvokeOnUi(() =>
                {
                    _ = SetFocusedInputAsync(query["text"] ?? "");
                    return new { ok = true };
                }),
                "/close-tab" => InvokeOnUi(() =>
                {
                    var tab = CurrentTab();
                    if (tab is not null && _tabs.SelectedIndex >= 0)
                    {
                        _closedTabs.Insert(0, new HistoryItem(tab.Title, tab.Url, DateTimeOffset.Now));
                        _browserTabs.RemoveAt(_tabs.SelectedIndex);
                        _tabs.TabPages.RemoveAt(_tabs.SelectedIndex);
                    }
                    return new { ok = true };
                }),
                "/theme" => InvokeOnUi(() =>
                {
                    ApplyTheme(query["background"] ?? "", query["foreground"] ?? "", query["accent"] ?? "");
                    return new { ok = true };
                }),
                "/restore-closed-tab" => InvokeOnUi(() =>
                {
                    if (_closedTabs.Count > 0)
                    {
                        var item = _closedTabs[0];
                        _closedTabs.RemoveAt(0);
                        _ = AddTabAsync(item.Url);
                        return new { ok = true, url = item.Url };
                    }
                    return new { ok = false, url = "" };
                }),
                _ => new { ok = false, error = "unknown path", path }
            };

            WriteJson(context, result);
        }
        catch (Exception ex)
        {
            WriteJson(context, new { ok = false, error = ex.Message }, 500);
        }
    }

    private T InvokeOnUi<T>(Func<T> action)
    {
        if (InvokeRequired)
        {
            return (T)Invoke(action);
        }

        return action();
    }

    private async Task InjectHintsAsync()
    {
        var tab = CurrentTab();
        if (tab?.View.CoreWebView2 is null)
        {
            return;
        }

        const string script = """
            (() => {
              document.querySelectorAll('.anansi-hint').forEach(e => e.remove());
              const links = Array.from(document.querySelectorAll('a,button,input,textarea,select'))
                .filter(e => {
                  const r = e.getBoundingClientRect();
                  return r.width > 0 && r.height > 0 && r.bottom > 0 && r.top < innerHeight;
                })
                .slice(0, 80);
              links.forEach((e, i) => {
                const r = e.getBoundingClientRect();
                const hint = document.createElement('span');
                hint.className = 'anansi-hint';
                hint.textContent = String(i + 1);
                hint.style.cssText = `position:fixed;left:${r.left}px;top:${r.top}px;z-index:2147483647;background:#ffeb3b;color:#111;border:1px solid #111;padding:1px 4px;font:12px sans-serif;`;
                document.body.appendChild(hint);
              });
              return links.length;
            })();
            """;
        await tab.View.CoreWebView2.ExecuteScriptAsync(script);
    }

    private void UpsertDownload(DownloadItem item)
    {
        _downloads.RemoveAll(existing => existing.Url == item.Url && existing.FileName == item.FileName);
        _downloads.Insert(0, item);
        if (_downloads.Count > 200)
        {
            _downloads.RemoveRange(200, _downloads.Count - 200);
        }
    }

    private async Task SearchPageAsync(string text)
    {
        var tab = CurrentTab();
        if (tab?.View.CoreWebView2 is null)
        {
            return;
        }

        var encoded = JsonSerializer.Serialize(text);
        var script = $$"""
            (() => {
              const q = {{encoded}};
              window.__anansiSearch = q;
              if (!q) return false;
              return window.find(q, false, false, true, false, true, false);
            })();
            """;
        await tab.View.CoreWebView2.ExecuteScriptAsync(script);
    }

    private async Task SearchNextAsync()
    {
        var tab = CurrentTab();
        if (tab?.View.CoreWebView2 is null)
        {
            return;
        }

        const string script = """
            (() => {
              const q = window.__anansiSearch || "";
              if (!q) return false;
              return window.find(q, false, false, true, false, true, false);
            })();
            """;
        await tab.View.CoreWebView2.ExecuteScriptAsync(script);
    }

    private async Task ScrollPageAsync(int amount)
    {
        var tab = CurrentTab();
        if (tab?.View.CoreWebView2 is null)
        {
            return;
        }

        var script = $"window.scrollBy({{ top: {amount}, behavior: 'smooth' }});";
        await tab.View.CoreWebView2.ExecuteScriptAsync(script);
    }


    private async Task<string> ExecuteStringAsync(string script)
    {
        var tab = CurrentTab();
        if (tab?.View.CoreWebView2 is null) return "";
        var result = await tab.View.CoreWebView2.ExecuteScriptAsync(script);
        try { return JsonSerializer.Deserialize<string>(result) ?? ""; }
        catch { return result.Trim('"'); }
    }

    private async Task ClickHintAsync(int number)
    {
        var script = $$"""
            (() => {
              const links = Array.from(document.querySelectorAll('a,button,input,textarea,select'))
                .filter(e => { const r=e.getBoundingClientRect(); return r.width>0 && r.height>0 && r.bottom>0 && r.top<innerHeight; })
                .slice(0,80);
              const target = links[{{number - 1}}];
              if (target) { target.focus(); target.click(); return true; }
              return false;
            })();
            """;
        await ExecuteStringAsync(script);
    }

    private async Task<object> GetHeadingsAsync()
    {
        var json = await ExecuteStringAsync("""
            JSON.stringify(Array.from(document.querySelectorAll('h1,h2,h3,h4,h5,h6')).map((e,i)=>({index:i,level:e.tagName,text:e.innerText.trim()})).filter(x=>x.text))
            """);
        return JsonSerializer.Deserialize<JsonElement>(string.IsNullOrWhiteSpace(json) ? "[]" : json);
    }

    private async Task JumpHeadingAsync(int index)
    {
        await ExecuteStringAsync($"document.querySelectorAll('h1,h2,h3,h4,h5,h6')[{index}]?.scrollIntoView({{behavior:'smooth',block:'start'}});");
    }

    private async Task<object> SearchTabsAsync(string query)
    {
        var results = new List<object>();
        for (var i = 0; i < _browserTabs.Count; i++)
        {
            var tab = _browserTabs[i];
            if (tab.View.CoreWebView2 is null) continue;
            var encoded = JsonSerializer.Serialize(query);
            var script = $$"""(() => document.body && document.body.innerText.toLowerCase().includes({{encoded}}.toLowerCase()))()""";
            var found = await tab.View.CoreWebView2.ExecuteScriptAsync(script);
            if (found == "true") results.Add(new { index = i, title = tab.Title, url = tab.Url });
        }
        return results.ToArray();
    }

    private async Task<object> GetReadableAsync()
    {
        var text = await ExecuteStringAsync("""
            (() => {
              const article = document.querySelector('article, main, [role=main]') || document.body;
              return article ? article.innerText : '';
            })()
            """);
        var tab = CurrentTab();
        return new { title = tab?.Title ?? "", url = tab?.Url ?? "", text };
    }

    private async Task<object> GetPageTextAsync()
    {
        var text = await ExecuteStringAsync("document.body ? document.body.innerText : ''");
        var tab = CurrentTab();
        return new { title = tab?.Title ?? "", url = tab?.Url ?? "", text };
    }

    private async Task<object> GetFocusedInputAsync()
    {
        var text = await ExecuteStringAsync("""
            (() => {
              const e = document.activeElement;
              return e && ('value' in e) ? e.value : '';
            })()
            """);
        return new { text };
    }

    private async Task SetFocusedInputAsync(string text)
    {
        var encoded = JsonSerializer.Serialize(text);
        await ExecuteStringAsync($$"""
            (() => {
              const e = document.activeElement;
              if (e && ('value' in e)) {
                e.value = {{encoded}};
                e.dispatchEvent(new Event('input', {bubbles:true}));
                e.dispatchEvent(new Event('change', {bubbles:true}));
              }
            })()
            """);
    }


    private void ApplyTheme(string background, string foreground, string accent)
    {
        var bg = ParseColor(background, Color.FromArgb(32, 32, 32));
        var fg = ParseColor(foreground, Color.White);
        var ac = ParseColor(accent, Color.FromArgb(80, 140, 255));
        BackColor = bg;
        ForeColor = fg;
        _keyGuide.BackColor = bg;
        _keyGuide.ForeColor = fg;
        _address.BackColor = bg;
        _address.ForeColor = fg;
        _tabs.BackColor = bg;
        _tabs.ForeColor = fg;
        foreach (Control control in Controls)
        {
            ApplyThemeToControl(control, bg, fg, ac);
        }
    }

    private static void ApplyThemeToControl(Control control, Color bg, Color fg, Color accent)
    {
        control.BackColor = bg;
        control.ForeColor = fg;
        if (control is Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = accent;
        }
        foreach (Control child in control.Controls)
        {
            ApplyThemeToControl(child, bg, fg, accent);
        }
    }

    private static Color ParseColor(string value, Color fallback)
    {
        try
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : ColorTranslator.FromHtml(value);
        }
        catch
        {
            return fallback;
        }
    }

    private static void WriteJson(HttpListenerContext context, object value, int statusCode = 200)
    {
        var json = JsonSerializer.Serialize(value);
        var bytes = Encoding.UTF8.GetBytes(json);
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.ContentLength64 = bytes.Length;
        context.Response.OutputStream.Write(bytes, 0, bytes.Length);
        context.Response.Close();
    }
}
