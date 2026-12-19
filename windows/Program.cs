using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace RDBDesktopOrganizer;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class MainForm : Form
{
    private readonly WebView2 _webView = new() { Dock = DockStyle.Fill };
    private readonly NotifyIcon _tray = new();
    private readonly System.Windows.Forms.Timer _hideTimer = new() { Interval = 400 };
    private bool _autoHide;
    private bool _expanded;
    private DateTime _lastInside = DateTime.Now;
    private readonly string _desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    private readonly string _appDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RDBDesktopOrganizer");
    private Dictionary<string, string> _paths = new(StringComparer.OrdinalIgnoreCase);

    public MainForm()
    {
        Text = "RDB Desktop Organizer";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(8, 20, 40);
        TransparencyKey = Color.FromArgb(8, 20, 40);
        StartPosition = FormStartPosition.Manual;
        var area = Screen.PrimaryScreen!.WorkingArea;
        Width = Math.Min(1120, area.Width - 24);
        Height = 118;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Bottom - Height - 6);
        Controls.Add(_webView);
        SetupTray();
        EnableAutoStart();
        _hideTimer.Tick += (_, _) =>
        {
            if (!_autoHide || !Visible) return;
            bool inside = Bounds.Contains(Cursor.Position);
            if (inside) { _lastInside = DateTime.Now; if (Top > Screen.PrimaryScreen!.WorkingArea.Bottom - Height - 6) SetExpanded(_expanded); }
            else if ((DateTime.Now - _lastInside).TotalSeconds > 2)
            {
                var area = Screen.PrimaryScreen!.WorkingArea;
                Location = new Point(Left, area.Bottom - 8);
            }
        };
        _hideTimer.Start();
        try { RegisterHotKey(Handle, 1, 0x0002 | 0x0001, (int)Keys.D); } catch { }
        Load += async (_, _) =>
        {
            try { await InitializeAsync(); }
            catch (Exception ex)
            {
                MessageBox.Show("RDB Desktop Organizer could not start.\n\n" + ex.Message,
                    "RDB Desktop Organizer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        };
    }

    private void SetupTray()
    {
        _tray.Icon = SystemIcons.Application;
        _tray.Text = "RDB Desktop Organizer";
        var menu = new ContextMenuStrip();
        menu.Items.Add("Show dock", null, (_, _) => { Show(); TopMost = true; });
        menu.Items.Add("Hide dock", null, (_, _) => Hide());
        var autoItem = new ToolStripMenuItem("Auto-hide dock") { CheckOnClick = true };
        autoItem.CheckedChanged += (_, _) => { _autoHide = autoItem.Checked; if (!_autoHide) SetExpanded(_expanded); };
        menu.Items.Add(autoItem);
        menu.Items.Add("Donation", null, (_, _) =>
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://rdb-bd.github.io/donate/") { UseShellExecute = true }));
        menu.Items.Add("Exit", null, (_, _) => { _tray.Visible = false; Close(); });
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => { Show(); TopMost = true; };
        _tray.Visible = true;
    }

    private static void EnableAutoStart()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", true);
            key?.SetValue("RDBDesktopOrganizer", "\"" + Application.ExecutablePath + "\"");
        }
        catch { }
    }

    private void SetExpanded(bool expanded)
    {
        _expanded = expanded;
        var area = Screen.PrimaryScreen!.WorkingArea;
        Height = expanded ? Math.Min(560, area.Height - 40) : 118;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Bottom - Height - 6);
        TopMost = true;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, int vk);

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) { if (Visible) Hide(); else { Show(); TopMost = true; } }
        base.WndProc(ref m);
    }

    private async Task InitializeAsync()
    {
        Directory.CreateDirectory(_appDir);
        var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(_appDir, "WebView2"));
        await _webView.EnsureCoreWebView2Async(env);
        var core = _webView.CoreWebView2;
        core.Settings.IsStatusBarEnabled = false;
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri) { UseShellExecute = true }); } catch { }
        };
        core.WebMessageReceived += (_, e) => HandleMessage(e.TryGetWebMessageAsString());
        try { _webView.DefaultBackgroundColor = Color.Transparent; } catch { }
        string indexPath = Path.Combine(_appDir, "dock.html");
        await File.WriteAllTextAsync(indexPath, BuildHtml());
        core.Navigate(new Uri(indexPath).AbsoluteUri);
    }

    private string BuildHtml()
    {
        string html = ReadEmbeddedHtml();
        var apps = ScanDesktop();
        string json = JsonSerializer.Serialize(apps);
        int start = html.IndexOf("apps:[", StringComparison.Ordinal);
        int end = html.IndexOf("]\n};", StringComparison.Ordinal);
        if (start >= 0 && end > start)
        {
            html = html[..(start + 5)] + json + html[end..];
        }
        return html;
    }

    private List<object> ScanDesktop()
    {
        var apps = new List<object>();
        _paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(_desktop)) return apps;
        foreach (string path in Directory.EnumerateFileSystemEntries(_desktop).OrderBy(p => p))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileName(path);
            if (name.Equals("desktop", StringComparison.OrdinalIgnoreCase)) continue;
            _paths[name] = path;
            var (group, c1, c2, icon) = Categorize(name, path);
            apps.Add(new { name, group, c1, c2, icon, img = IconBase64(path) });
        }
        return apps;
    }

    private static string IconBase64(string path)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon == null) return "";
            using var bmp = icon.ToBitmap();
            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
        }
        catch { return ""; }
    }

    private static (string, string, string, string) Categorize(string name, string path)
    {
        string n = name.ToLowerInvariant();
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (n.Contains("rdb") || n.Contains("mister download")) return ("rdb", "#0e6b4a", "#0b4a33", "doc");
        if (n.Contains("chrome") || n.Contains("brave") || n.Contains("firefox") || n.Contains("edge") || n.Contains("opera"))
            return ("browsers", "#1f6fd6", "#1464c8", "globe");
        if (n.Contains("vlc") || n.Contains("winamp") || n.Contains("spotify") || ext is ".mp3" or ".mp4" or ".mkv" or ".avi")
            return ("media", "#ff8a1e", "#d95d00", "play");
        if (n.Contains("telegram") || n.Contains("whatsapp") || n.Contains("messenger") || n.Contains("discord"))
            return ("chat", "#25d366", "#128c7e", "plane");
        if (ext is ".pdf" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or ".txt")
            return ("tools", "#2f7fe0", "#1b4f9c", "note");
        if (n.Contains("nvidia") || n.Contains("amd") || n.Contains("ryzen") || n.Contains("this pc") || n.Contains("recycle"))
            return ("system", "#455a6b", "#263238", "cpu");
        return ("tools", "#7a4fd0", "#5b3aa8", "layers");
    }

    private string LogPath => Path.Combine(_appDir, "undo-log.json");

    private void HandleMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        try
        {
            using var doc = JsonDocument.Parse(message);
            string action = doc.RootElement.GetProperty("action").GetString() ?? "";
            if (action == "organize") Organize(doc.RootElement.GetProperty("state"));
            else if (action is "undo" or "restore") Restore();
            else if (action == "launch") Launch(doc.RootElement.GetProperty("name").GetString() ?? "");
            else if (action == "expand") SetExpanded(true);
            else if (action == "collapse") SetExpanded(false);
            else if (action == "hide") Hide();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "RDB Desktop Organizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void Launch(string name)
    {
        try
        {
            if (_paths.TryGetValue(name, out string? path) && (File.Exists(path) || Directory.Exists(path)))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
                return;
            }
            string target = name.ToLowerInvariant() switch
            {
                "this pc" => "shell:MyComputerFolder",
                "recycle bin" => "shell:RecycleBinFolder",
                _ => ""
            };
            if (target.Length > 0)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", target) { UseShellExecute = true });
            else
                MessageBox.Show("Could not find: " + name, "RDB Desktop Organizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not open " + name + ".\n\n" + ex.Message, "RDB Desktop Organizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void Organize(JsonElement state)
    {
        var groups = new Dictionary<string, string>();
        foreach (var g in state.GetProperty("groups").EnumerateArray())
            groups[g.GetProperty("id").GetString() ?? ""] = g.GetProperty("name").GetString() ?? "Group";

        var moves = new List<object>();
        foreach (var app in state.GetProperty("apps").EnumerateArray())
        {
            string name = app.GetProperty("name").GetString() ?? "";
            string groupId = app.GetProperty("group").GetString() ?? "tools";
            if (!_paths.TryGetValue(name, out string? source) || !File.Exists(source) && !Directory.Exists(source)) continue;
            string folderName = groups.TryGetValue(groupId, out string? gn) ? gn : "Tools";
            string folder = Path.Combine(_desktop, folderName);
            if (string.Equals(Path.GetDirectoryName(source), folder, StringComparison.OrdinalIgnoreCase)) continue;
            Directory.CreateDirectory(folder);
            string dest = Path.Combine(folder, Path.GetFileName(source));
            if (File.Exists(dest) || Directory.Exists(dest)) continue;
            if (Directory.Exists(source)) Directory.Move(source, dest); else File.Move(source, dest);
            moves.Add(new { from = source, to = dest });
        }
        File.WriteAllText(LogPath, JsonSerializer.Serialize(moves));
        MessageBox.Show(moves.Count + " item(s) organized into group folders on your Desktop.\n\nUse Undo or Restore in the app to move everything back.",
            "RDB Desktop Organizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void Restore()
    {
        if (!File.Exists(LogPath)) return;
        using var doc = JsonDocument.Parse(File.ReadAllText(LogPath));
        int count = 0;
        foreach (var move in doc.RootElement.EnumerateArray().Reverse())
        {
            string from = move.GetProperty("from").GetString() ?? "";
            string to = move.GetProperty("to").GetString() ?? "";
            if (File.Exists(from) || Directory.Exists(from)) continue;
            if (Directory.Exists(to)) { Directory.Move(to, from); count++; }
            else if (File.Exists(to)) { File.Move(to, from); count++; }
        }
        File.Delete(LogPath);
        MessageBox.Show(count + " item(s) restored to your Desktop.",
            "RDB Desktop Organizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static string ReadEmbeddedHtml()
    {
        var asm = Assembly.GetExecutingAssembly();
        string name = asm.GetManifestResourceNames()
            .First(n => n.EndsWith("dock.html", StringComparison.OrdinalIgnoreCase));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
