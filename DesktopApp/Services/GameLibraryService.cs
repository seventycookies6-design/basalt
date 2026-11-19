using System.IO;
using FlowShield.Models;
using Microsoft.Win32;

namespace FlowShield.Services;

/// <summary>
/// Finds the games Steam and the Epic Games Launcher have installed, by
/// reading the files those launchers keep about their own libraries
/// (overhaul item 25). The reading is <see cref="GameLibraries"/>'s; this is
/// only where the files are.
///
/// Nothing here needs admin rights or the network: one value from the
/// current user's registry, and files any user can read. A launcher that is
/// not installed, or a file that is missing or unreadable, is simply no
/// games from that launcher.
/// </summary>
public static class GameLibraryService
{
    public static GameLibraryScan Discover()
    {
        var steamFolders = new List<string>();
        var games = new List<InstalledGame>();

        try { Steam(steamFolders, games); }
        catch (Exception ex) { Log.Warn($"game libraries: Steam could not be read: {ex.Message}"); }

        try { Epic(games); }
        catch (Exception ex) { Log.Warn($"game libraries: Epic could not be read: {ex.Message}"); }

        Log.Info($"game libraries: {steamFolders.Count} Steam folder(s), {games.Count} game(s)");
        return new GameLibraryScan(steamFolders, games);
    }

    /// <summary>Where Steam is installed: what Steam itself recorded for this user, else its default folder.</summary>
    private static string? SteamFolder()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is string recorded && recorded.Trim().Length > 0)
            {
                var folder = recorded.Trim().Replace('/', '\\');
                if (Directory.Exists(folder)) return folder;
            }
        }
        catch
        {
            // No Steam key, or not readable: fall through to the default folder.
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (string.IsNullOrEmpty(programFiles)) return null;
        var standard = Path.Combine(programFiles, "Steam");
        return Directory.Exists(standard) ? standard : null;
    }

    private static void Steam(List<string> gameFolders, List<InstalledGame> games)
    {
        var steam = SteamFolder();
        if (steam is null) return;

        // Steam's own folder is always a library; the file lists the others
        // (and, in newer versions, Steam's own as well).
        var libraries = new List<string> { steam };
        foreach (var listFile in new[]
                 {
                     Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
                     Path.Combine(steam, "config", "libraryfolders.vdf"),
                 })
        {
            foreach (var folder in GameLibraries.SteamLibraryFolders(ReadText(listFile)))
            {
                var normal = FolderBlock.Normalize(folder);
                if (normal is null) continue;
                if (!libraries.Any(known => string.Equals(FolderBlock.Normalize(known), normal,
                        StringComparison.OrdinalIgnoreCase)))
                    libraries.Add(normal);
            }
        }

        foreach (var library in libraries)
        {
            var steamApps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamApps)) continue;

            var common = FolderBlock.Normalize(GameLibraries.SteamGamesFolder(library));
            if (common is null) continue;
            if (Directory.Exists(common)) gameFolders.Add(common);

            IEnumerable<string> manifests;
            try { manifests = Directory.EnumerateFiles(steamApps, "appmanifest_*.acf").ToList(); }
            catch { continue; }

            foreach (var manifest in manifests)
            {
                var game = GameLibraries.SteamGame(ReadText(manifest), library);
                if (game is null || !Directory.Exists(game.Folder)) continue;
                games.Add(game with { IconExe = IconExe(game.Folder) });
            }
        }
    }

    private static void Epic(List<InstalledGame> games)
    {
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (string.IsNullOrEmpty(programData)) return;
        var manifests = Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(manifests)) return;

        foreach (var file in Directory.EnumerateFiles(manifests, "*.item").ToList())
        {
            var game = GameLibraries.EpicGame(ReadText(file));
            if (game is null || !Directory.Exists(game.Folder)) continue;
            games.Add(game with { IconExe = IconExe(game.Folder) });
        }
    }

    /// <summary>A file's text, or null when it is missing, locked or too large to be one of these files.</summary>
    private static string? ReadText(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > 4 * 1024 * 1024) return null;
            return File.ReadAllText(path);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// An exe to take the game's icon from: the largest one at the top of its
    /// folder that is not an installer or a crash reporter. Display only; the
    /// block is by folder and does not depend on it.
    /// </summary>
    private static string? IconExe(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).EnumerateFiles("*.exe", SearchOption.TopDirectoryOnly)
                .Where(f => !AppPicker.IsNotAnApp(Path.GetFileNameWithoutExtension(f.Name),
                    Path.GetFileNameWithoutExtension(f.Name)))
                .OrderByDescending(f => f.Length)
                .FirstOrDefault()?.FullName;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Folders no blocklist entry may cover, whatever a settings file says:
    /// see <see cref="FolderBlock.IsTooBroad"/>.
    /// </summary>
    public static IReadOnlyList<string> KeepWhole { get; } = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            AppContext.BaseDirectory,
        }
        .Where(folder => !string.IsNullOrWhiteSpace(folder)).ToList();

    /// <summary>Nothing inside Windows' own folder is ever blocked by folder.</summary>
    public static IReadOnlyList<string> NeverInside { get; } = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        }
        .Where(folder => !string.IsNullOrWhiteSpace(folder)).ToList();
}
