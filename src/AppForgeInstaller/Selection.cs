using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AppForgeInstaller;

internal sealed class Selection
{
    public List<AppItem> Apps { get; private set; } = new List<AppItem>();
    public string Error { get; private set; } = "";

    public static Selection Of(IEnumerable<AppItem> apps) => new Selection { Apps = apps.ToList() };

    public static Selection Read()
    {
        var exe = Application.ExecutablePath;
        var embedded = FromFileEnd(exe);
        if (embedded.Count > 0) return Of(embedded);
        var manifest = SelectionManifest.Read(exe, Catalog.Items);
        // Never fall back to the file name when a setup file exists but is invalid.
        if (manifest.Found)
            return manifest.Valid ? Of(manifest.Apps) : new Selection { Error = manifest.Error };
        return Of(FromFileName(Path.GetFileNameWithoutExtension(exe)));
    }

    // The website adds the chosen catalog numbers after the end of the program, so the file can have any name.
    // Only numbers from the built-in catalog are accepted.
    internal static List<AppItem> FromFileEnd(string path)
    {
        try
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var tail = new byte[(int)Math.Min(1024, file.Length)];
                file.Seek(-tail.Length, SeekOrigin.End);
                var read = 0;
                while (read < tail.Length) { var n = file.Read(tail, read, tail.Length - read); if (n == 0) break; read += n; }
                var match = Regex.Match(Encoding.ASCII.GetString(tail), @"\nAPPFORGE_SELECTION_V1:(\d{1,3}(?:\.\d{1,3}){0,167}):END\n\z");
                if (!match.Success) return new List<AppItem>();
                var ids = new HashSet<int>(match.Groups[1].Value.Split('.').Select(int.Parse));
                return Catalog.Items.Where(a => ids.Contains(a.Index)).ToList();
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return new List<AppItem>(); }
    }

    // Older downloads carry the selection in the file name. The website wrote 21 bytes as exactly 28 Base64URL characters. Requiring that length
    // keeps ordinary names such as "AppForge-Windows" from being decoded as a random selection.
    // Suffixes added by browsers and Explorer, such as " (1)", "(1)" and " - Copy", are ignored.
    internal static List<AppItem> FromFileName(string name)
    {
        var match = Regex.Match(name, @"^AppForge-([A-Za-z0-9_-]{28})(?![A-Za-z0-9_-])", RegexOptions.IgnoreCase);
        if (!match.Success) return new List<AppItem>();
        var bits = Convert.FromBase64String(match.Groups[1].Value.Replace('-', '+').Replace('_', '/'));
        return Catalog.Items.Where(a => (bits[a.Index / 8] & (1 << (a.Index % 8))) != 0).ToList();
    }
}
