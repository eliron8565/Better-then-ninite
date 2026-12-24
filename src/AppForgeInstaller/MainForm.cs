using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AppForgeInstaller;

internal sealed class MainForm : Form
{
    const string Website = "https://eliron8565.github.io/Better-then-ninite/";
    static readonly Color Back = Color.FromArgb(246, 248, 252), Surface = Color.White, Ink = Color.FromArgb(24, 34, 48),
        Muted = Color.FromArgb(88, 103, 124), Blue = Color.FromArgb(37, 99, 215), Green = Color.FromArgb(22, 125, 77),
        Amber = Color.FromArgb(158, 88, 10), Red = Color.FromArgb(185, 45, 55);

    sealed class Row { public Label State; public ProgressBar Bar; public AppState Result = AppState.Waiting; }

    readonly Selection selection;
    readonly bool preview;
    readonly Dictionary<AppItem, Row> rows = new Dictionary<AppItem, Row>();
    readonly Label headline = new Label(), status = new Label(), count = new Label();
    readonly ProgressBar overall = new ProgressBar();
    readonly Button cancel = new Button(), retry = new Button(), close = new Button(), log = new Button(), website = new Button();
    readonly ToolTip tips = new ToolTip();
    CancellationTokenSource stop;
    bool busy;

    internal int RowCount => rows.Count;
    internal bool HasManualLink => rows.Values.Any(r => r.State is LinkLabel);

    public MainForm(Selection selection, bool preview = false)
    {
        this.selection = selection; this.preview = preview;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        Text = "AppForge"; Font = new Font("Segoe UI", 10); BackColor = Back; ForeColor = Ink;
        ClientSize = new Size(680, 560); MinimumSize = new Size(560, 420); StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { /* default icon */ }
        BuildLayout();
        ResumeLayout(true);
        Shown += async (_, __) =>
        {
            if (preview) BeginInvoke((Action)Close);
            else if (Automatic.Any()) await Install(Automatic.ToList());
            else if (selection.Apps.Count > 0) Finish();
        };
        FormClosing += (_, e) =>
        {
            if (!busy) return;
            var answer = MessageBox.Show(this, "Apps are still installing. Stop and close AppForge?", "AppForge", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer == DialogResult.Yes) stop?.Cancel(); else e.Cancel = true;
        };
    }

    IEnumerable<AppItem> Automatic => selection.Apps.Where(a => !a.IsManual);

    void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 20, 24, 18), ColumnCount = 1, RowCount = 5 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var height in new[] { 46, 30, 34 }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        Controls.Add(root);

        var broken = selection.Error.Length > 0; var empty = selection.Apps.Count == 0;
        Fill(headline, broken ? "This setup file cannot be used" : empty ? "No apps selected yet" : "Getting ready…", Ink);
        headline.Font = new Font("Segoe UI Semibold", 19);
        Fill(status, broken ? selection.Error : empty ? "Choose your apps on the website, then download the installer from there." : Plural(selection.Apps.Count) + " selected.", broken ? Red : Muted);
        root.Controls.Add(headline, 0, 0); root.Controls.Add(status, 0, 1);

        var line = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Visible = !empty };
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); line.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
        overall.Dock = DockStyle.Fill; overall.Margin = new Padding(3, 8, 3, 14); overall.Maximum = Math.Max(1, Automatic.Count());
        Fill(count, "", Muted); count.TextAlign = ContentAlignment.TopRight; count.Padding = new Padding(0, 5, 0, 0);
        line.Controls.Add(overall, 0, 0); line.Controls.Add(count, 1, 0);
        root.Controls.Add(line, 0, 2);

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Surface, Margin = new Padding(3, 0, 3, 8), Visible = !empty };
        var list = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 0, Padding = new Padding(8, 6, 8, 6) };
        list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42)); list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40)); list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18));
        list.SuspendLayout();
        foreach (var app in selection.Apps.OrderBy(a => a.IsManual)) AddRow(list, app);
        list.ResumeLayout();
        scroll.Controls.Add(list); root.Controls.Add(scroll, 0, 3);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = Padding.Empty };
        Setup(close, "Close", (_, __) => Close(), empty); Setup(website, "Choose apps", (_, __) => Open(Website), empty, true);
        Setup(retry, "Retry failed", async (_, __) => await Install(rows.Where(r => r.Value.Result == AppState.Failed || r.Value.Result == AppState.Cancelled).Select(r => r.Key).ToList()), false, true);
        Setup(cancel, "Cancel", (_, __) => { cancel.Enabled = false; status.Text = "Stopping…"; stop?.Cancel(); }, false);
        Setup(log, "Show log", (_, __) => { if (File.Exists(Log.FilePath)) Open(Log.FilePath); }, false);
        buttons.Controls.AddRange(new Control[] { close, website, retry, cancel, log });
        root.Controls.Add(buttons, 0, 4);
    }

    void AddRow(TableLayoutPanel list, AppItem app)
    {
        var row = new Row();
        var name = new Label(); Fill(name, app.Name, Ink); name.TextAlign = ContentAlignment.MiddleLeft;
        if (app.IsManual)
        {
            var link = new LinkLabel { LinkColor = Blue, ActiveLinkColor = Blue, VisitedLinkColor = Muted, AccessibleDescription = "Opens the official download page for " + app.Name };
            link.LinkClicked += (_, __) => { Open(app.Url); link.LinkVisited = true; };
            row.State = link;
        }
        else row.State = new Label();
        Fill(row.State, app.IsManual ? "Open download page" : "Waiting", Muted); row.State.TextAlign = ContentAlignment.MiddleLeft;
        row.Bar = new ProgressBar { Dock = DockStyle.Fill, Margin = new Padding(6, 14, 6, 14), MarqueeAnimationSpeed = 30, Visible = false };
        var index = list.RowCount++; list.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        list.Controls.Add(name, 0, index); list.Controls.Add(row.State, 1, index); list.Controls.Add(row.Bar, 2, index);
        rows[app] = row;
    }

    static void Fill(Label label, string text, Color color)
    { label.AutoSize = false; label.Dock = DockStyle.Fill; label.AutoEllipsis = true; label.Text = text; label.ForeColor = color; }

    static void Setup(Button button, string caption, EventHandler click, bool visible, bool primary = false)
    {
        button.Text = caption; button.AutoSize = true; button.MinimumSize = new Size(96, 38); button.Padding = new Padding(8, 2, 8, 2);
        button.Margin = new Padding(8, 8, 0, 0); button.Visible = visible; button.Click += click;
        button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderColor = primary ? Blue : Color.FromArgb(200, 210, 224);
        button.BackColor = primary ? Blue : Surface; button.ForeColor = primary ? Color.White : Ink;
    }

    static string Plural(int n) => n == 1 ? "1 app" : n + " apps";

    void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, "Could not open " + target + "\n" + ex.Message, "AppForge", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    async Task Install(List<AppItem> apps)
    {
        if (busy || apps.Count == 0) return;
        busy = true; stop = new CancellationTokenSource(); KeepAwake(true);
        cancel.Enabled = cancel.Visible = true; retry.Visible = close.Visible = log.Visible = false;
        headline.Text = "Installing your apps"; status.ForeColor = Muted; status.Text = "Checking Windows Package Manager…";
        foreach (var app in apps) Show(app, AppState.Waiting, "Waiting", 0);
        UpdateTotals();
        try
        {
            var winget = await InstallEngine.FindWinget(text => status.Text = text);
            if (winget == null) { WingetMissing(apps); return; }
            status.Text = "You can keep using your PC. Windows may ask for permission for some apps.";
            await Task.Run(() => new InstallEngine(winget, (app, state, text, percent) =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try { BeginInvoke((Action)(() => { Show(app, state, text, percent); UpdateTotals(); })); } catch (InvalidOperationException) { /* window closed */ }
            }, stop.Token).Run(apps));
        }
        catch (Exception ex) { Log.Write("Unexpected error: " + ex); status.Text = ex.Message; }
        finally { busy = false; KeepAwake(false); if (!IsDisposed) BeginInvoke((Action)Finish); }
    }

    void WingetMissing(List<AppItem> apps)
    {
        foreach (var app in apps) Show(app, AppState.Failed, "Needs App Installer", 0);
        var answer = MessageBox.Show(this, "Windows needs Microsoft's free “App Installer” before AppForge can install apps.\n\nOpen it in the Microsoft Store now? When it finishes, come back and choose “Retry failed”.",
            "One thing is missing", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (answer == DialogResult.Yes) Open("ms-windows-store://pdp/?productid=9NBLGGH4NNS1");
    }

    void Show(AppItem app, AppState state, string text, int percent)
    {
        var row = rows[app]; row.Result = state;
        if (row.State.Text != text) { row.State.Text = text; tips.SetToolTip(row.State, text); }
        row.State.ForeColor = state == AppState.Failed ? Red : state == AppState.Working ? Blue
            : state == AppState.Installed || state == AppState.UpToDate ? Green
            : state == AppState.RestartNeeded || state == AppState.Unconfirmed ? Amber : Muted;
        row.Bar.Visible = state == AppState.Working;
        var style = percent < 0 ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
        if (row.Bar.Style != style) row.Bar.Style = style;
        if (percent >= 0) row.Bar.Value = Math.Min(100, percent);
    }

    int Count(params AppState[] states) => rows.Count(r => !r.Key.IsManual && states.Contains(r.Value.Result));

    void UpdateTotals()
    {
        var total = Automatic.Count(); var done = total - Count(AppState.Waiting, AppState.Working);
        overall.Value = Math.Min(overall.Maximum, done); count.Text = $"{done} of {total}";
    }

    void Finish()
    {
        UpdateTotals();
        int failed = Count(AppState.Failed), cancelled = Count(AppState.Cancelled), check = Count(AppState.Unconfirmed), restart = Count(AppState.RestartNeeded);
        int ready = Count(AppState.Installed, AppState.UpToDate, AppState.RestartNeeded, AppState.Unconfirmed), manual = selection.Apps.Count(a => a.IsManual);
        headline.Text = cancelled > 0 ? "Stopped" : failed > 0 ? Plural(failed) + " could not be installed" : ready > 0 ? "Your apps are ready" : "Finish these yourself";
        var parts = new List<string>();
        if (ready > 0) parts.Add(Plural(ready) + " ready.");
        if (failed > 0) parts.Add("The reason is next to each app.");
        if (check > 0) parts.Add("Check the ones marked in orange.");
        if (restart > 0) parts.Add("Restart your PC to finish.");
        if (manual > 0) parts.Add(Plural(manual) + " to download yourself, using the links.");
        status.Text = string.Join(" ", parts); status.ForeColor = Muted;
        cancel.Visible = false; close.Visible = true; retry.Visible = failed + cancelled > 0; log.Visible = failed > 0;
        Log.Write("Finished: " + status.Text + (failed > 0 ? $" ({failed} failed)" : ""));
    }

    // Stop the PC from sleeping halfway through; the screen may still turn off.
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    static void KeepAwake(bool on)
    { try { SetThreadExecutionState(on ? 0x80000001 : 0x80000000); } catch (Exception) { /* optional */ } }
}
