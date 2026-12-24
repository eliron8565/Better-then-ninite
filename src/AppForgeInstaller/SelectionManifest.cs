using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace AppForgeInstaller;

internal sealed class ManifestSelectionResult
{
    public bool Found { get; }
    public bool Valid { get; }
    public IReadOnlyList<AppItem> Apps { get; }
    public string Error { get; }
    public ManifestSelectionResult(bool found, bool valid, IReadOnlyList<AppItem> apps, string error)
    { Found = found; Valid = valid; Apps = apps; Error = error; }
}

// A sidecar setup manifest does not modify the EXE and therefore preserves code signatures.
// Only known catalog entries are accepted; no arbitrary commands or package IDs are trusted.
internal static class SelectionManifest
{
    private const string ManifestName = "appforge-setup.json";
    private const string ManifestFormat = "appforge-windows-manifest";
    private const long MaximumBytes = 64 * 1024;

    internal static ManifestSelectionResult Read(string executablePath, IReadOnlyList<AppItem> catalog)
    {
        var none = new AppItem[0];
        var path = Path.Combine(Path.GetDirectoryName(executablePath) ?? ".", ManifestName);
        if (!File.Exists(path)) return new ManifestSelectionResult(false, false, none, "");

        ManifestSelectionResult Fail(string detail) =>
            new ManifestSelectionResult(true, false, none, "Invalid appforge-setup.json: " + detail);

        try
        {
            var info = new FileInfo(path);
            if (info.Length == 0 || info.Length > MaximumBytes)
                return Fail("file is empty or larger than 64 KB.");

            if (!(new JavaScriptSerializer().DeserializeObject(File.ReadAllText(path)) is Dictionary<string, object> root))
                return Fail("unsupported format or version.");
            object Get(IDictionary<string, object> from, string key) => from.TryGetValue(key, out var value) ? value : null;

            if (!(Get(root, "format") is string format) || format != ManifestFormat ||
                !(Get(root, "schemaVersion") is int version) || version != 1)
                return Fail("unsupported format or version.");

            if (!(Get(root, "exeSha256") is string expected) || !Regex.IsMatch(expected, @"^[a-fA-F0-9]{64}\z"))
                return Fail("a valid executable SHA-256 is required.");

            // Check the actual EXE before accepting a selection from its adjacent file.
            using (var stream = File.OpenRead(executablePath))
            using (var sha = SHA256.Create())
            {
                var digest = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                if (!digest.Equals(expected, StringComparison.OrdinalIgnoreCase))
                    return Fail("installer SHA-256 mismatch. Download a fresh ZIP and extract both files.");
            }

            if (!(Get(root, "apps") is ICollection choices) || choices is IDictionary || choices.Count < 1 || choices.Count > 168)
                return Fail("apps must contain between 1 and 168 items.");

            var known = catalog.ToDictionary(a => a.Index);
            var seen = new HashSet<int>();
            var selected = new List<AppItem>();
            foreach (var choice in choices)
            {
                if (!(choice is Dictionary<string, object> entry) ||
                    !(Get(entry, "index") is int id) || !known.TryGetValue(id, out var app) || !seen.Add(id) ||
                    !(Get(entry, "packageId") is string package) || package != app.PackageId ||
                    !(Get(entry, "name") is string name) || name != app.Name)
                    return Fail("unknown, duplicated or mismatched app. Nothing was installed.");
                selected.Add(app);
            }
            return new ManifestSelectionResult(true, true, selected, "");
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is InvalidOperationException)
        {
            return Fail("unreadable or malformed setup file (" + ex.GetType().Name + ").");
        }
    }
}
