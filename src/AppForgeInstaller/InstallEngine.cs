using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AppForgeInstaller;

internal enum AppState { Waiting, Working, Installed, UpToDate, RestartNeeded, Unconfirmed, Failed, Cancelled }

/// <summary>
/// Installs apps with Winget. Results come from Winget's exit codes, never from its text, because that
/// text is translated on non-English Windows. "winget install" also updates an app that is already
/// present, so each app needs one command.
/// Several commands run at once so downloads overlap. Winget holds a system-wide lock while an installer
/// runs, so the installers themselves still run one at a time.
/// </summary>
internal sealed class InstallEngine
{
    const int Parallel = 3;
    readonly string winget;
    readonly Action<AppItem, AppState, string, int> report; // app, state, message, percent (-1 = unknown)
    readonly CancellationToken token;
    readonly ConcurrentDictionary<int, Process> running = new ConcurrentDictionary<int, Process>();

    public InstallEngine(string winget, Action<AppItem, AppState, string, int> report, CancellationToken token)
    {
        this.winget = winget; this.report = report; this.token = token;
    }

    public async Task<Dictionary<AppItem, AppState>> Run(IReadOnlyList<AppItem> apps)
    {
        var results = new ConcurrentDictionary<AppItem, AppState>();
        using (token.Register(KillAll))
        {
            if (apps.Count > 1) await PrepareSources(apps[0]);
            var queue = new ConcurrentQueue<AppItem>(apps);
            await Task.WhenAll(Enumerable.Range(0, Math.Min(Parallel, apps.Count)).Select(async _ =>
            {
                while (!token.IsCancellationRequested && queue.TryDequeue(out var app))
                    results[app] = await InstallOne(app);
            }));
            foreach (var app in queue) { report(app, AppState.Cancelled, "Cancelled", 0); results[app] = AppState.Cancelled; }
            if (!token.IsCancellationRequested) await Confirm(results);
        }
        return results.ToDictionary(x => x.Key, x => x.Value);
    }

    // Open (and refresh, when stale) the package list once, before several commands need it together.
    async Task PrepareSources(AppItem app)
    {
        var check = await Exec(winget, ListArgs(app), null);
        if (ExitCodes.IsSourceProblem(check.Code) && !token.IsCancellationRequested)
            await Exec(winget, "source update --disable-interactivity", null);
    }

    async Task<AppState> InstallOne(AppItem app)
    {
        for (var attempt = 1; ; attempt++)
        {
            report(app, AppState.Working, attempt == 1 ? "Starting…" : "Trying again…", -1);
            ExecResult result;
            try
            {
                result = await Exec(winget, $"install --id \"{app.Id}\" --exact --source {app.Source} --silent " +
                    "--accept-package-agreements --accept-source-agreements --disable-interactivity",
                    line => { var p = ProgressText.Parse(line); if (p != null) report(app, AppState.Working, p.Item1, p.Item2); });
            }
            catch (Exception ex)
            {
                Log.Write($"{app.Name} ({app.PackageId}): {ex}");
                report(app, AppState.Failed, "Winget could not start", 0);
                return AppState.Failed;
            }
            if (token.IsCancellationRequested) { report(app, AppState.Cancelled, "Cancelled", 0); return AppState.Cancelled; }

            var outcome = ExitCodes.Explain(result.Code);
            Log.Write($"{app.Name} ({app.PackageId}): exit 0x{result.Code:X8}, attempt {attempt}, {outcome.Item2}");
            if (outcome.Item1 == AppState.Failed)
            {
                if (attempt == 1 && ExitCodes.IsTemporary(result.Code))
                {
                    report(app, AppState.Working, "Connection problem, trying again…", -1);
                    try { await Task.Delay(3000, token); } catch (OperationCanceledException) { }
                    if (!token.IsCancellationRequested) continue;
                }
                Log.Write("  Winget said: " + result.Tail);
            }
            report(app, outcome.Item1, outcome.Item2, outcome.Item1 == AppState.Failed ? 0 : 100);
            return outcome.Item1;
        }
    }

    // Winget returned success. Check that Windows really lists the app, without calling it a failure:
    // some installers register themselves only after a first start or a restart.
    async Task Confirm(ConcurrentDictionary<AppItem, AppState> results)
    {
        var queue = new ConcurrentQueue<AppItem>(results.Where(r => r.Value == AppState.Installed).Select(r => r.Key));
        await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            while (!token.IsCancellationRequested && queue.TryDequeue(out var app))
            {
                var code = (await Exec(winget, ListArgs(app), null)).Code;
                if (code != ExitCodes.NotFound || token.IsCancellationRequested) continue;
                results[app] = AppState.Unconfirmed;
                Log.Write($"{app.Name} ({app.PackageId}): installer succeeded, but the app is not in the installed list.");
                report(app, AppState.Unconfirmed, "Finished, please check it opens", 100);
            }
        }));
    }

    static string ListArgs(AppItem app) =>
        $"list --id \"{app.Id}\" --exact --source {app.Source} --accept-source-agreements --disable-interactivity";

    // ---- finding Winget

    public static async Task<string> FindWinget(Action<string> status)
    {
        var found = await Probe();
        if (found != null) return found;
        // On a freshly installed Windows, App Installer can be present but not yet registered for this user.
        // This is Microsoft's documented way to register it.
        status("Preparing Windows Package Manager…");
        var powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        try
        {
            await new InstallEngine("", null, CancellationToken.None).Exec(powershell,
                "-NoProfile -NonInteractive -Command \"Add-AppxPackage -RegisterByFamilyName -MainPackage Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\"", null);
        }
        catch (Exception ex) { Log.Write("Could not register App Installer: " + ex.Message); }
        for (var i = 0; i < 5; i++)
        {
            found = await Probe();
            if (found != null) return found;
            await Task.Delay(1500);
        }
        return null;
    }

    static async Task<string> Probe()
    {
        var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
        foreach (var candidate in new[] { "winget", alias })
        {
            try { if ((await new InstallEngine("", null, CancellationToken.None).Exec(candidate, "--version", null)).Code == 0) return candidate; }
            catch (Exception) { /* not available under this name */ }
        }
        return null;
    }

    // ---- running commands

    sealed class ExecResult { public int Code; public string Tail = ""; }

    async Task<ExecResult> Exec(string file, string args, Action<string> onLine)
    {
        var info = new ProcessStartInfo(file, args)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        using (var process = new Process { StartInfo = info })
        {
            var last = new Queue<string>();
            void Line(string line)
            {
                if (string.IsNullOrWhiteSpace(line)) return;
                onLine?.Invoke(line);
                // Keep readable text only; spinner and progress frames say nothing useful in a log.
                if (line.Count(char.IsLetter) < 4 || ProgressText.Parse(line) != null) return;
                lock (last) { last.Enqueue(line.Trim()); if (last.Count > 6) last.Dequeue(); }
            }
            process.Start();
            running[process.Id] = process;
            try
            {
                if (token.IsCancellationRequested) Kill(process);
                await Task.WhenAll(ReadLines(process.StandardOutput, Line), ReadLines(process.StandardError, Line));
                await Task.Run(() => process.WaitForExit());
                lock (last) return new ExecResult { Code = process.ExitCode, Tail = string.Join(" | ", last) };
            }
            finally { running.TryRemove(process.Id, out _); }
        }
    }

    static async Task ReadLines(StreamReader reader, Action<string> onLine)
    {
        string line;
        while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null) onLine(line);
    }

    void KillAll() { foreach (var process in running.Values) Kill(process); }

    static void Kill(Process process)
    {
        try
        {
            var taskkill = Path.Combine(Environment.SystemDirectory, "taskkill.exe");
            Process.Start(new ProcessStartInfo(taskkill, $"/PID {process.Id} /T /F") { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
        }
        catch (Exception) { try { process.Kill(); } catch (Exception) { /* already gone */ } }
    }
}

/// <summary>Reads Winget progress lines. Numbers and units look the same in every display language.</summary>
internal static class ProgressText
{
    static readonly Regex Size = new Regex(@"(\d+(?:[.,]\d+)?)\s*(B|KB|MB|GB)\s*/\s*(\d+(?:[.,]\d+)?)\s*(B|KB|MB|GB)", RegexOptions.Compiled);
    static readonly Regex Percent = new Regex(@"(?<![\d.,])(100|[1-9]?\d)\s*%", RegexOptions.Compiled);

    public static Tuple<string, int> Parse(string line)
    {
        var size = Size.Match(line);
        if (size.Success)
        {
            double done = Bytes(size, 1), total = Bytes(size, 3);
            if (total <= 0) return null;
            var percent = (int)Math.Max(0, Math.Min(100, done * 100 / total));
            return Tuple.Create(percent >= 100 ? "Installing…" : $"Downloading {percent}%", percent >= 100 ? -1 : percent);
        }
        // Block characters mean a drawn progress bar; a bare percentage elsewhere may be ordinary text.
        var plain = Percent.Match(line);
        if (!plain.Success || line.IndexOfAny(new[] { '█', '▒', '░' }) < 0) return null;
        var value = int.Parse(plain.Groups[1].Value, CultureInfo.InvariantCulture);
        return Tuple.Create(value >= 100 ? "Installing…" : $"Working {value}%", value >= 100 ? -1 : value);
    }

    static double Bytes(Match m, int group)
    {
        var number = double.Parse(m.Groups[group].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        switch (m.Groups[group + 1].Value) { case "KB": return number * 1024; case "MB": return number * 1048576; case "GB": return number * 1073741824; default: return number; }
    }
}

/// <summary>Winget exit codes, from Microsoft's returnCodes.md.</summary>
internal static class ExitCodes
{
    public const int NotFound = unchecked((int)0x8A150014);

    public static bool IsSourceProblem(int code)
    {
        switch (unchecked((uint)code))
        {
            case 0x8A15000A: case 0x8A15000B: case 0x8A15000F: case 0x8A15003F: case 0x8A150045: case 0x8A15004B: return true;
            default: return false;
        }
    }

    static bool IsNetwork(uint code) =>
        code == 0x8A150008 || code == 0x8A150040 || code == 0x8A150086 || code == 0x8A150107 ||
        (code >= 0x80072EE0 && code <= 0x80072FFF); // Windows internet errors

    public static bool IsTemporary(int code)
    {
        var c = unchecked((uint)code);
        return IsNetwork(c) || IsSourceProblem(code) || c == 0x8A150102 || c == 0x8A15006D;
    }

    public static Tuple<AppState, string> Explain(int code)
    {
        var c = unchecked((uint)code);
        if (c == 0) return Tuple.Create(AppState.Installed, "Installed");
        switch (c)
        {
            case 0x8A15002B: case 0x8A15004F: return Tuple.Create(AppState.UpToDate, "Already up to date");
            case 0x8A150061: case 0x8A15010D: case 0x8A15010E: case 0x8A15008E: case 0x8A150050: case 0x8A150068:
                return Tuple.Create(AppState.UpToDate, "Already installed");
            case 0x8A150109: case 0x8A15010B: return Tuple.Create(AppState.RestartNeeded, "Installed, restart needed");
            case 0x8A150011: return Fail("Download did not pass the safety check");
            case 0x8A150010: case 0x8A150113: return Fail("Not available for this PC");
            case 0x8A150014: case 0x8A150017: return Fail("No longer in the Winget catalog");
            case 0x8A150019: return Fail("Needs administrator rights");
            case 0x8A150056: return Fail("Run AppForge without administrator rights");
            case 0x8A15001B: case 0x8A15001C: case 0x8A15003A: case 0x8A15010F: return Fail("Blocked by your organization");
            case 0x8A150101: case 0x8A150103: case 0x8A150111: return Fail("Close the app, then retry");
            case 0x8A150102: return Fail("Another install is running, retry later");
            case 0x8A150105: return Fail("Not enough disk space");
            case 0x8A15010A: return Fail("Restart the PC, then retry");
            case 0x8A15010C: return Fail("Permission was declined");
        }
        if (IsNetwork(c)) return Fail("Internet problem, please retry");
        if (IsSourceProblem(code)) return Fail("Winget catalog did not load, please retry");
        return Fail($"Installer error 0x{c:X8}");
    }

    static Tuple<AppState, string> Fail(string message) => Tuple.Create(AppState.Failed, message);
}

internal static class Log
{
    static readonly object Gate = new object();
    public static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AppForge", "history.log");

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
        }
        catch (Exception) { /* logging must never stop an install */ }
    }
}
