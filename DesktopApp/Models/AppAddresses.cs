namespace FlowShield.Models;

/// <summary>
/// Where this build finds its license server and its website, and the rule
/// for what a settings file may say about them.
///
/// The two addresses used to be ordinary settings with these values as their
/// defaults, so the first save froze them into every installed copy: after a
/// host move, each copy that had ever run would keep activating, buying and
/// opening Terms and help at the old host. Now a settings file holds an
/// address only when someone chose a different one (the --dev field in
/// Settings, or --server= / --website= from the test suite). Anything else
/// means "this build's address", which a new build can change.
/// </summary>
public static class AppAddresses
{
    /// <summary>This build's license server.</summary>
    public const string LicenseServer = "https://flowshield-license-server.onrender.com";

    /// <summary>This build's website: the store page, Terms, privacy and help live under it.</summary>
    public const string Website = "https://basaltfocus.com";

    /// <summary>
    /// Addresses earlier builds shipped as the license server default. A
    /// settings file holding one of these never chose it, so it is not an
    /// override. When <see cref="LicenseServer"/> changes, its old value goes
    /// here in the same change.
    /// </summary>
    public static readonly IReadOnlyList<string> EarlierLicenseServers = Array.Empty<string>();

    /// <summary>The same for <see cref="Website"/>.</summary>
    public static readonly IReadOnlyList<string> EarlierWebsites =
        ["https://seventycookies6-design.github.io/flowshield", "https://basalt-9qg.pages.dev"];

    /// <summary>
    /// What to keep of an address read from a settings file or typed in: null
    /// when it is empty, this build's own address, or an address an earlier
    /// build shipped as its default; otherwise the address, trimmed. Compared
    /// without regard to case or a trailing slash.
    /// </summary>
    public static string? AsOverride(string? value, string buildDefault, IEnumerable<string> earlierDefaults)
    {
        var trimmed = (value ?? "").Trim();
        if (trimmed.Length == 0) return null;
        if (Same(trimmed, buildDefault) || earlierDefaults.Any(earlier => Same(trimmed, earlier))) return null;
        return trimmed;
    }

    /// <summary>The address in force: the override when there is one, else this build's.</summary>
    public static string Effective(string? overrideValue, string buildDefault) =>
        string.IsNullOrWhiteSpace(overrideValue) ? buildDefault : overrideValue.Trim();

    /// <summary>The help page under a website address; this build's website when none is given.</summary>
    public static string SupportPage(string? website) =>
        $"{Effective(website, Website).TrimEnd('/')}/support.html";

    private static bool Same(string a, string b) =>
        string.Equals(a.TrimEnd('/'), b.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
}
