using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AppForgeInstaller;

/// <summary>Command-line checks used by GitHub Actions. Exit code 0 means success.</summary>
internal static class Checks
{
    public static int SelfTest()
    {
        var items = Catalog.Items;
        if (items.Length < 163 || items.Select(x => x.Index).Distinct().Count() != items.Length) return 10;
        if (items.Any(x => x.Index < 0 || x.Index > 167 || string.IsNullOrWhiteSpace(x.Name))) return 11;
        if (items.Any(x => !x.IsManual && !Regex.IsMatch(x.PackageId, @"^(msstore:[A-Za-z0-9]+|[A-Za-z0-9.+_-]+)\z"))) return 12;

        // File names: only a full website token selects apps.
        var token = new string('_', 28);
        foreach (var name in new[] { "AppForge-Windows", "AppForge-Windows (1)", "AppForge", "AppForge-Installer", "AppForge-" + token + "A" })
            if (Selection.FromFileName(name).Count != 0) return 13;
        foreach (var suffix in new[] { "", " (1)", "(1)", " - Copy" })
            if (Selection.FromFileName("AppForge-" + token + suffix).Count != items.Length) return 14;

        // Progress lines, in several number formats.
        if (ProgressText.Parse("  ██████▒▒▒▒  12.5 MB / 50.0 MB")?.Item2 != 25) return 15;
        if (ProgressText.Parse("  ██████▒▒▒▒  512 KB / 1,00 MB")?.Item2 != 50) return 16;
        if (ProgressText.Parse("  ██████████  50.0 MB / 50.0 MB")?.Item1 != "Installing…") return 17;
        if (ProgressText.Parse("Found 7-Zip [7zip.7zip] Version 24.09") != null) return 18;

        // Exit codes decide the result, whatever language Winget speaks.
        if (ExitCodes.Explain(0).Item1 != AppState.Installed) return 19;
        if (ExitCodes.Explain(-1978335189).Item1 != AppState.UpToDate) return 20;
        if (ExitCodes.Explain(-1978334967).Item1 != AppState.RestartNeeded) return 21;
        if (ExitCodes.Explain(-1978335215).Item1 != AppState.Failed || ExitCodes.IsTemporary(-1978335215)) return 22;
        if (!ExitCodes.IsTemporary(-1978335224) || ExitCodes.NotFound != -1978335212) return 23;
        return 0;
    }

    public static int VerifySelection(string expectedCsv)
    {
        var expected = new HashSet<int>();
        foreach (var raw in expectedCsv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(raw, out var index) || index < 0 || index > 167) return 20;
            expected.Add(index);
        }
        return expected.SetEquals(Selection.Read().Apps.Select(x => x.Index)) ? 0 : 21; // empty list = nothing selected
    }

    public static int UiSmoke()
    {
        Program.StartUi();
        using (var form = new MainForm(Selection.Of(Catalog.Items.Where(a => a.Index == 0 || a.Index == 44 || a.Index == 158)), preview: true))
        {
            if (form.RowCount != 3 || !form.HasManualLink) return 71;
            Application.Run(form);
        }
        return 0;
    }

    // Real installs with the same engine the window uses. Needs a disposable CI machine and explicit opt-in.
    public static async Task<int> RealInstallSmoke()
    {
        if (Environment.GetEnvironmentVariable("APPFORGE_CI_REAL_INSTALL") != "YES") return 80;
        using (var output = new StreamWriter(Path.Combine(Path.GetTempPath(), "appforge-smoke.txt")) { AutoFlush = true })
        {
            var ids = new[] { "Helix.Helix", "Giorgiotani.Peazip", "voidtools.Everything", "PuTTY.PuTTY" };
            var apps = ids.Select(id => Catalog.Items.Single(a => a.PackageId == id)).ToList();
            var winget = await InstallEngine.FindWinget(output.WriteLine);
            if (winget == null) { output.WriteLine("Winget unavailable"); return 81; }
            var clock = Stopwatch.StartNew(); var seen = new HashSet<string>(); var percents = 0;
            void Report(AppItem app, AppState state, string text, int percent)
            {
                lock (seen)
                {
                    if (text.StartsWith("Downloading")) percents++;
                    if (seen.Add(app.Name + Regex.Replace(text, @"\d+%", ""))) output.WriteLine($"{clock.Elapsed.TotalSeconds,6:0.0}s  {app.Name}: {text}");
                }
            }
            var first = await new InstallEngine(winget, Report, CancellationToken.None).Run(apps);
            output.WriteLine($"FRESH INSTALL: {clock.Elapsed.TotalSeconds:0.0}s, {percents} download progress updates");
            if (first.Count != apps.Count || first.Values.Any(s => s != AppState.Installed)) return 84;

            clock.Restart(); seen.Clear();
            var second = await new InstallEngine(winget, Report, CancellationToken.None).Run(apps);
            output.WriteLine($"SECOND RUN (nothing to do): {clock.Elapsed.TotalSeconds:0.0}s");
            return second.Values.All(s => s == AppState.UpToDate) ? 0 : 85;
        }
    }
}
