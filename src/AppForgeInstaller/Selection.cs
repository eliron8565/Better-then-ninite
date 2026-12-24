using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        var manifest = SelectionManifest.Read(exe, Catalog.Items);
        // Never fall back to the file name when a setup file exists but is invalid.
        if (manifest.Found)
            return manifest.Valid ? Of(manifest.Apps) : new Selection { Error = manifest.Error };
        return Of(FromFileName(Path.GetFileNameWithoutExtension(exe)));
    }

    // The website always writes 21 bytes as exactly 28 Base64URL characters. Requiring that length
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
