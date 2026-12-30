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

internal sealed class MainForm : Form
{
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly TextBox _address = new() { Dock = DockStyle.Fill };
    private readonly List<BrowserTab> _browserTabs = [];
    private readonly List<HistoryItem> _history = [];
    private readonly HttpListener _listener = new();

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

        Controls.Add(_tabs);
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
