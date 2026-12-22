using System.Text;
using System.Text.Json;

namespace FlowShield.Models;

/// <summary>
/// A game a launcher has installed, found by reading the launcher's own
/// files (overhaul item 25). Blocking by exe name missed games started from
/// a launcher, and the picker could not find Steam or Epic games at all.
/// </summary>
/// <param name="Store">"steam" or "epic".</param>
/// <param name="Id">The store's id for it: Steam's appid, Epic's AppName.</param>
/// <param name="Name">The name the store shows.</param>
/// <param name="Folder">Where it is installed. Any program inside is that game.</param>
public sealed record InstalledGame(string Store, string Id, string Name, string Folder)
{
    /// <summary>An exe to take the picker's icon from, when one was found. Display only.</summary>
    public string? IconExe { get; init; }

    /// <summary>What the picker and the blocklist know it by: "steam:730".</summary>
    public string Key => $"{Store}:{Id}";
}

/// <summary>What the launchers on this PC have installed, and where.</summary>
/// <param name="SteamGameFolders">Each Steam library's games folder (steamapps\common), which does not hold Steam itself.</param>
/// <param name="Games">Every installed game, Steam's and Epic's.</param>
public sealed record GameLibraryScan(IReadOnlyList<string> SteamGameFolders, IReadOnlyList<InstalledGame> Games)
{
    public static readonly GameLibraryScan Empty = new(Array.Empty<string>(), Array.Empty<InstalledGame>());

    /// <summary>The folders a whole-library entry covers today: "steam" or "epic".</summary>
    public IReadOnlyList<string> FoldersOf(string library) => library switch
    {
        GameLibraries.Steam => SteamGameFolders,
        // Epic has no one games folder; its launcher lists each game's own.
        GameLibraries.Epic => Games.Where(g => g.Store == GameLibraries.Epic).Select(g => g.Folder)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
        _ => Array.Empty<string>(),
    };
}

/// <summary>
/// One node of Valve's KeyValues text, the format of libraryfolders.vdf and
/// appmanifest_*.acf: a value, or a block of named children.
/// </summary>
public sealed class KeyValuesNode
{
    public string? Value { get; init; }
    public List<(string Key, KeyValuesNode Node)> Children { get; } = new();

    /// <summary>The first child with this name, whatever its capitalisation; Steam has changed that between versions.</summary>
    public KeyValuesNode? Find(string key) =>
        Children.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase)).Node;

    /// <summary>A child's text, trimmed; null when it is missing, a block or empty.</summary>
    public string? Text(string key)
    {
        var value = Find(key)?.Value?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }
}

/// <summary>
/// Reads Valve's KeyValues text. Tolerant by design: these are another
/// program's files, so a missing brace, a stray comment, an unquoted word or
/// single backslashes in a path give the best reading available and never an
/// exception. Pure, so tier 1 runs it on text.
/// </summary>
public static class KeyValues
{
    private const int MaxDepth = 32;

    /// <summary>The file as one unnamed block holding its top-level keys. Never null.</summary>
    public static KeyValuesNode Parse(string? text)
    {
        var root = new KeyValuesNode();
        var tokens = Tokens(text ?? "").GetEnumerator();
        ReadBlock(tokens, root, 0);
        return root;
    }

    private static void ReadBlock(IEnumerator<(string Text, bool Quoted)> tokens, KeyValuesNode into, int depth)
    {
        while (tokens.MoveNext())
        {
            var key = tokens.Current;
            if (!key.Quoted && key.Text == "}") return;
            if (!key.Quoted && key.Text == "{") continue;       // a block with no name: skip the brace

            if (!tokens.MoveNext()) return;                      // a key with nothing after it
            var value = tokens.Current;

            if (!value.Quoted && value.Text == "{")
            {
                var block = new KeyValuesNode();
                if (depth < MaxDepth) ReadBlock(tokens, block, depth + 1);
                into.Children.Add((key.Text, block));
            }
            else if (!value.Quoted && value.Text == "}")
            {
                return;                                          // a key, then the block ended
            }
            else
            {
                into.Children.Add((key.Text, new KeyValuesNode { Value = value.Text }));
            }
        }
    }

    private static IEnumerable<(string Text, bool Quoted)> Tokens(string text)
    {
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c) || c == '\uFEFF') { i++; continue; }

            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }

            if (c == '{' || c == '}')
            {
                i++;
                yield return (c.ToString(), false);
                continue;
            }

            if (c == '"')
            {
                var value = new StringBuilder();
                i++;
                while (i < text.Length && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < text.Length)
                    {
                        var next = text[i + 1];
                        switch (next)
                        {
                            case '\\': value.Append('\\'); i += 2; continue;
                            case '"': value.Append('"'); i += 2; continue;
                            case 'n': value.Append('\n'); i += 2; continue;
                            case 't': value.Append('\t'); i += 2; continue;
                        }
                        // Not an escape Steam writes: an old file with single
                        // backslashes in a path. Keep the backslash.
                    }
                    value.Append(text[i]);
                    i++;
                }
                i++;                                             // the closing quote, or the end
                yield return (value.ToString(), true);
                continue;
            }

            var start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('{' or '}' or '"')) i++;
            var word = text[start..i];
            // "[$WIN32]" after a value is a platform condition, not a key.
            if (word.StartsWith('[') && word.EndsWith(']')) continue;
            yield return (word, false);
        }
    }
}

/// <summary>What Steam's and Epic's own files say is installed. Pure: text in, games out.</summary>
public static class GameLibraries
{
    public const string Steam = "steam";
    public const string Epic = "epic";

    /// <summary>The group the picker lists games under.</summary>
    public const string PickerGroup = "Games";

    /// <summary>Steam's own runtime packages, which it lists like games and which are not ones.</summary>
    private static readonly HashSet<string> SteamToolIds = new(StringComparer.Ordinal) { "228980" };

    private static readonly string[] SteamToolNames =
    {
        "Steamworks Common Redistributables", "Steam Linux Runtime", "Proton ",
    };

    /// <summary>
    /// The library folders in libraryfolders.vdf, as written. Both shapes
    /// Steam has used: a block per library with a "path", and the older
    /// number-to-path lines.
    /// </summary>
    public static IReadOnlyList<string> SteamLibraryFolders(string? libraryFoldersVdf)
    {
        var root = KeyValues.Parse(libraryFoldersVdf);
        var list = root.Find("libraryfolders");
        if (list is null) return Array.Empty<string>();

        var folders = new List<string>();
        foreach (var (key, node) in list.Children)
        {
            if (key.Length == 0 || !key.All(char.IsAsciiDigit)) continue;      // "contentstatsid" and the like
            var path = (node.Value ?? node.Text("path"))?.Trim();
            if (string.IsNullOrEmpty(path)) continue;
            if (!folders.Contains(path, StringComparer.OrdinalIgnoreCase)) folders.Add(path);
        }
        return folders;
    }

    /// <summary>A Steam library's games folder: where every game lives, and Steam itself does not.</summary>
    public static string SteamGamesFolder(string libraryFolder) =>
        libraryFolder.Replace('/', '\\').TrimEnd('\\') + @"\steamapps\common";

    /// <summary>
    /// The game one appmanifest_*.acf describes, or null when the file is
    /// not a game's: unreadable, without a name or folder, one of Steam's
    /// own runtime packages, or naming a folder outside the games folder.
    /// </summary>
    public static InstalledGame? SteamGame(string? appManifestAcf, string libraryFolder)
    {
        var app = KeyValues.Parse(appManifestAcf).Find("AppState");
        if (app is null) return null;

        var id = app.Text("appid");
        var name = app.Text("name");
        var installDir = app.Text("installdir");
        if (id is null || name is null || installDir is null) return null;

        // "installdir" is one folder's name. Anything else would point the
        // block somewhere the manifest has no business pointing it.
        // Windows drops trailing dots and spaces, so a name made only of them
        // is the games folder itself: blocking one game would block them all.
        if (installDir.TrimEnd(' ', '.').Length == 0 || installDir.IndexOfAny(new[] { '\\', '/', ':' }) >= 0) return null;

        if (SteamToolIds.Contains(id)
            || SteamToolNames.Any(tool => name.StartsWith(tool, StringComparison.OrdinalIgnoreCase)))
            return null;

        return new InstalledGame(Steam, id, name, SteamGamesFolder(libraryFolder) + "\\" + installDir);
    }

    /// <summary>
    /// The game one Epic manifest (.item, JSON) describes, or null: not
    /// JSON, no name or folder, an unfinished install, add-on content that
    /// lives inside another game, or something that is not a game (Unreal
    /// Engine installs the same way).
    /// </summary>
    public static InstalledGame? EpicGame(string? manifestJson)
    {
        if (string.IsNullOrWhiteSpace(manifestJson)) return null;
        try
        {
            using var document = JsonDocument.Parse(manifestJson, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip,
            });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            var name = Text(root, "DisplayName");
            var folder = Text(root, "InstallLocation");
            if (name is null || folder is null) return null;

            if (root.TryGetProperty("bIsIncompleteInstall", out var incomplete)
                && incomplete.ValueKind == JsonValueKind.True) return null;

            var appName = Text(root, "AppName");
            var mainGame = Text(root, "MainGameAppName");
            if (appName is not null && mainGame is not null
                && !string.Equals(appName, mainGame, StringComparison.OrdinalIgnoreCase)) return null;

            if (root.TryGetProperty("AppCategories", out var categories)
                && categories.ValueKind == JsonValueKind.Array && categories.GetArrayLength() > 0
                && !categories.EnumerateArray().Any(c => c.ValueKind == JsonValueKind.String
                    && string.Equals(c.GetString(), "games", StringComparison.OrdinalIgnoreCase)))
                return null;

            var id = appName ?? Text(root, "CatalogItemId") ?? name;
            return new InstalledGame(Epic, id, name, folder.Replace('/', '\\').TrimEnd('\\'));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString()?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>What the "All Steam games" and "All Epic games" entries are called.</summary>
    public static string LibraryName(string library) => library == Steam ? "All Steam games" : "All Epic games";

    /// <summary>The blocklist's name for a whole library: "steam:all".</summary>
    public static string LibraryKey(string library) => library + ":all";

    /// <summary>
    /// The picker's "Games" entries: each whole library that has a games
    /// folder, then each installed game by name. Blocked by folder, so a game
    /// started from its launcher under any exe name is still that game.
    /// </summary>
    public static List<PickerEntry> PickerEntries(GameLibraryScan scan)
    {
        var entries = new List<PickerEntry>();

        foreach (var library in new[] { Steam, Epic })
        {
            var folders = scan.FoldersOf(library);
            if (folders.Count == 0) continue;
            entries.Add(new PickerEntry
            {
                Name = LibraryName(library),
                Source = PickerSource.Installed,
                Group = PickerGroup,
                Key = LibraryKey(library),
                Library = library,
                Folders = folders.ToList(),
                SourceText = library == Steam ? "Steam library" : "Epic library",
                Note = library == Steam
                    ? "Every game in your Steam library folders. Steam itself stays open."
                    : "Every game the Epic Games Launcher has installed. The launcher itself stays open.",
            });
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in scan.Games.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (!seen.Add(game.Key)) continue;
            entries.Add(new PickerEntry
            {
                Name = game.Name,
                Source = PickerSource.Installed,
                Group = PickerGroup,
                Key = game.Key,
                Folders = new List<string> { game.Folder },
                ExePath = game.IconExe,
                SourceText = game.Store == Steam ? "Steam game" : "Epic game",
            });
        }
        return entries;
    }
}

/// <summary>
/// The rule for a blocklist entry that blocks by folder (overhaul item 25):
/// a process is that entry's when its executable is inside one of the
/// entry's folders. Compared on normalised full paths with a separator on
/// the end, without regard to case, so C:\Games does not claim
/// C:\GamesOther. Pure: no file system, no processes.
/// </summary>
public static class FolderBlock
{
    /// <summary>
    /// A full Windows path in one spelling: backslashes, no "." or "..", no
    /// doubled or trailing separators, no \\?\ prefix. Null when it is not a
    /// full path (no drive or share), which can never be matched safely.
    /// </summary>
    public static string? Normalize(string? path)
    {
        var s = (path ?? "").Trim().Trim('"').Trim().Replace('/', '\\');
        if (s.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) s = @"\\" + s[8..];
        else if (s.StartsWith(@"\\?\", StringComparison.Ordinal)) s = s[4..];

        string root;
        string rest;
        if (s.Length >= 3 && char.IsAsciiLetter(s[0]) && s[1] == ':' && s[2] == '\\')
        {
            root = char.ToUpperInvariant(s[0]) + @":\";
            rest = s[3..];
        }
        else if (s.StartsWith(@"\\", StringComparison.Ordinal))
        {
            var parts = s[2..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return null;                       // a share needs a server and a name
            root = $@"\\{parts[0]}\{parts[1]}\";
            rest = string.Join('\\', parts.Skip(2));
        }
        else
        {
            return null;
        }

        var segments = new List<string>();
        foreach (var raw in rest.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (raw == ".") continue;
            if (raw == "..")
            {
                if (segments.Count > 0) segments.RemoveAt(segments.Count - 1);
                continue;
            }
            // Windows drops trailing dots and spaces from a name.
            var segment = raw.TrimEnd(' ', '.');
            if (segment.Length > 0) segments.Add(segment);
        }
        return root + string.Join('\\', segments);
    }

    /// <summary>A folder, normalised, with its separator on the end: "C:\Games\". Null when it is not a full path.</summary>
    public static string? NormalizeFolder(string? folder)
    {
        var path = Normalize(folder);
        if (path is null) return null;
        return path.EndsWith('\\') ? path : path + '\\';
    }

    /// <summary>Whether a file's full path is inside a folder, at any depth.</summary>
    public static bool IsInside(string? filePath, string? folder)
    {
        var file = Normalize(filePath);
        var parent = NormalizeFolder(folder);
        if (file is null || parent is null) return false;
        return file.Length > parent.Length && file.StartsWith(parent, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether a folder is one Basalt refuses to block by, however it got
    /// onto a blocklist: a whole drive or share, a folder that holds one of
    /// <paramref name="keepWhole"/> (Windows, Program Files, the user's
    /// profile, Basalt's own folder), or anything inside
    /// <paramref name="neverInside"/> (Windows). The picker never offers
    /// these; a hand-edited settings file could.
    /// </summary>
    public static bool IsTooBroad(string? folder, IEnumerable<string> keepWhole, IEnumerable<string> neverInside)
    {
        var parent = NormalizeFolder(folder);
        if (parent is null) return true;

        var root = parent.StartsWith(@"\\", StringComparison.Ordinal)
            ? parent.Split('\\', StringSplitOptions.RemoveEmptyEntries).Length <= 2
            : parent.Length <= 3;
        if (root) return true;

        foreach (var kept in keepWhole)
        {
            var keep = NormalizeFolder(kept);
            if (keep is not null && keep.StartsWith(parent, StringComparison.OrdinalIgnoreCase)) return true;
        }
        foreach (var system in neverInside)
        {
            var inside = NormalizeFolder(system);
            if (inside is not null && parent.StartsWith(inside, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>
    /// The folders a whole-library entry ("All Epic games") covers: the ones
    /// saved with it, and the ones the library has today. Epic lists each
    /// game's own folder, so a game installed after the entry was saved is
    /// only in the second. Never fewer than were saved: a launcher that
    /// could not be read takes nothing away. Still subject to
    /// <see cref="Usable"/>, like any folder.
    /// </summary>
    public static IEnumerable<string> WithLibrary(IEnumerable<string>? saved, IEnumerable<string>? today) =>
        (saved ?? Array.Empty<string>()).Concat(today ?? Array.Empty<string>());

    /// <summary>An entry's folders that may be blocked by: normalised, without the too-broad ones and repeats.</summary>
    public static List<string> Usable(IEnumerable<string>? folders, IEnumerable<string> keepWhole,
                                      IEnumerable<string> neverInside)
    {
        var usable = new List<string>();
        foreach (var folder in folders ?? Array.Empty<string>())
        {
            var normal = NormalizeFolder(folder);
            if (normal is null || IsTooBroad(normal, keepWhole, neverInside)) continue;
            if (!usable.Contains(normal, StringComparer.OrdinalIgnoreCase)) usable.Add(normal);
        }
        return usable;
    }

    /// <summary>
    /// The entry a process belongs to by where its executable is, or null.
    /// A critical process is never anyone's, whatever folder it runs from:
    /// that check is here, inside the rule, so no caller can skip it.
    /// </summary>
    public static T? TargetFor<T>(string? processName, string? exePath,
                                  IReadOnlyList<(string Folder, T Target)> folders,
                                  Func<string, bool> isCritical) where T : class
    {
        if (folders.Count == 0 || string.IsNullOrWhiteSpace(exePath)) return null;
        if (string.IsNullOrWhiteSpace(processName) || isCritical(processName)) return null;

        var file = Normalize(exePath);
        if (file is null) return null;
        foreach (var (folder, target) in folders)
        {
            var parent = NormalizeFolder(folder);
            if (parent is not null && file.Length > parent.Length
                && file.StartsWith(parent, StringComparison.OrdinalIgnoreCase))
                return target;
        }
        return null;
    }

    /// <summary>
    /// The name of the folder directly under <paramref name="folder"/> that
    /// holds the file: in steamapps\common that is the game's own folder,
    /// which is how a whole-library entry names the game it stopped. Null
    /// when the file sits in the folder itself or outside it.
    /// </summary>
    public static string? ChildFolderName(string? filePath, string? folder)
    {
        var file = Normalize(filePath);
        var parent = NormalizeFolder(folder);
        if (file is null || parent is null) return null;
        if (file.Length <= parent.Length || !file.StartsWith(parent, StringComparison.OrdinalIgnoreCase)) return null;

        var rest = file[parent.Length..];
        var cut = rest.IndexOf('\\');
        return cut > 0 ? rest[..cut] : null;
    }
}
