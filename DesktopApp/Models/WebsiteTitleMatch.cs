using System.Text.RegularExpressions;

namespace FlowShield.Models;

/// <summary>
/// The website notice (launch checklist F10, the interim before the browser
/// extension): which blocked website, if any, a browser window's title names.
///
/// Basalt cannot see inside a browser without an extension, and the timid
/// blocker rules out the hosts file and DNS. What it can read is the title of
/// the window in front, which browsers build from the page's own title and
/// their name: "Lofi beats - YouTube - Google Chrome". So this matches a site
/// by its name in that title. It is approximate on purpose and says so: a
/// search for "youtube tutorial" names YouTube too, and a page whose title
/// never says where it is will not be seen. A wrong guess costs one calm
/// notice, never a closed window: the notice is the whole intervention.
///
/// Kept free of Win32 so the matching can be tested on its own (tier 1).
/// </summary>
public static class WebsiteTitleMatch
{
    /// <summary>
    /// Browsers whose window titles are read, by process name. Anything else is
    /// never looked at: a document called "Reddit notes" in Word is not Reddit.
    /// </summary>
    public static readonly IReadOnlySet<string> Browsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "chromium",
        "arc", "librewolf", "waterfox", "floorp", "zen", "thorium", "yandex",
    };

    /// <summary>How many sites one profile may hold. Plenty for a blocklist; keeps a sweep cheap.</summary>
    public const int MaxSites = 50;

    /// <summary>
    /// A browser's own name at the end of its window title, which is not part
    /// of the page. Stripped first so that blocking google.com does not match
    /// every "- Google Chrome" window.
    /// </summary>
    private static readonly Regex BrowserSuffix = new(
        @"\s+[-–—]\s+(Google Chrome|Microsoft Edge|Mozilla Firefox( Private Browsing)?|Firefox|"
        + @"Brave|Opera|Vivaldi|Chromium|Arc|LibreWolf|Waterfox|Floorp|Zen Browser|Thorium|Yandex Browser)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex HostShape = new(
        @"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)*$",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// Second-level labels that sit under a country code, so bbc.co.uk is
    /// "bbc" and not "co".
    /// </summary>
    private static readonly HashSet<string> SecondLevel = new(StringComparer.OrdinalIgnoreCase)
    {
        "co", "com", "org", "net", "ac", "gov", "edu",
    };

    /// <summary>
    /// What the customer typed, as the site it means: "https://www.YouTube.com/watch?v=1"
    /// is "youtube.com". Null when it is not a website at all, so the page can
    /// say so instead of storing something that will never match.
    /// </summary>
    public static string? Normalize(string? input)
    {
        var s = (input ?? "").Trim().ToLowerInvariant();
        var scheme = s.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) s = s[(scheme + 3)..];

        var end = s.IndexOfAny(new[] { '/', '?', '#' });
        if (end >= 0) s = s[..end];

        var at = s.LastIndexOf('@');
        if (at >= 0) s = s[(at + 1)..];

        var port = s.IndexOf(':');
        if (port >= 0) s = s[..port];

        s = s.Trim('.');
        if (s.StartsWith("www.", StringComparison.Ordinal)) s = s[4..];

        return s.Length is > 0 and <= 253 && HostShape.IsMatch(s) ? s : null;
    }

    /// <summary>
    /// The name a site goes by in a title: youtube.com is "youtube",
    /// music.youtube.com is "youtube", bbc.co.uk is "bbc". A bare word is itself.
    /// </summary>
    public static string Keyword(string host)
    {
        var labels = host.Split('.');
        if (labels.Length == 1) return host;

        var take = labels.Length - 1;   // drop the top-level domain
        if (labels.Length >= 3 && labels[^1].Length == 2 && SecondLevel.Contains(labels[^2]))
            take--;                     // and the "co" of co.uk
        return labels[take - 1];
    }

    /// <summary>
    /// Subdomains that are the same site by another door, so m.facebook.com
    /// and old.reddit.com go by their site's own name. Two-letter labels
    /// (en, de, uk) count as well: they are language and country editions.
    /// </summary>
    private static readonly HashSet<string> SameSiteSubdomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "www", "m", "mobile", "web", "app", "old", "new", "beta", "touch", "lite", "amp", "open", "secure", "login",
    };

    /// <summary>
    /// Site names that are also everyday words. A title saying "Apple pie
    /// recipe" or "medium rare" is not apple.com or medium.com, so these match
    /// only where a title puts the site's own name: as a whole part of it
    /// ("iPhone - Apple", "A story | Medium"), not as a word in a sentence.
    /// </summary>
    private static readonly HashSet<string> EverydayWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "apple", "medium", "amazon", "target", "indeed", "box", "wish", "line", "signal", "zoom", "meet", "teams",
        "office", "live", "word", "mail", "maps", "news", "play", "drive", "photos", "music", "video", "prime",
        "steam", "slack", "notion", "snap", "kick", "rumble", "threads", "chess", "weather", "wired", "time",
        "people", "vice", "vox", "slate", "quest", "origin", "epic", "battle", "express", "booking", "linear",
        "canvas", "blackboard", "monster", "match", "bumble", "hinge", "outlook", "discover", "chase", "square",
        "stripe", "shop", "gap", "next", "sky", "now", "max", "peacock", "paramount", "ask", "answers", "stack",
        "pocket", "guardian", "independent", "mirror", "sun", "times", "post", "star", "metro", "standard",
        "telegraph", "atlantic", "economist", "fortune", "variety", "billboard", "genius", "tidal", "pandora",
        "audible", "brilliant", "league",
    };

    /// <summary>
    /// Sites whose tabs go by a name their address does not hold. Gmail's
    /// title never says "mail" or "google.com"; X's ends in "/ X".
    /// </summary>
    private static readonly Dictionary<string, string[]> KnownNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mail.google.com"] = new[] { "Gmail" },
        ["news.ycombinator.com"] = new[] { "Hacker News" },
        ["outlook.live.com"] = new[] { "Outlook" },
        ["outlook.office.com"] = new[] { "Outlook" },
        ["outlook.office365.com"] = new[] { "Outlook" },
        ["x.com"] = new[] { "X", "Twitter" },
        ["twitter.com"] = new[] { "Twitter", "X" },
    };

    /// <summary>What separates the parts of a title: "Page - Site", "Story | by A | Medium", "Home / X".</summary>
    private static readonly Regex PartSeparator = new(
        @"\s+[-–—|·•/:]\s+|:\s+|\s*\|\s*",
        RegexOptions.CultureInvariant);

    /// <summary>Not the site's name: a "(3)" count in front, Edge's "and 2 more pages", a "(United Kingdom)" behind.</summary>
    private static readonly Regex PartNoise = new(
        @"^\(\d+\+?\)\s*|\s+and \d+ more (pages?|tabs?)$|\s*\([^()]*\)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The subdomain labels that make a host its own place on a site:
    /// "mail" for mail.google.com, "music" for music.youtube.com, none for
    /// youtube.com, m.youtube.com or bbc.co.uk.
    /// </summary>
    public static IReadOnlyList<string> OwnSubdomains(string host)
    {
        var labels = host.Split('.');
        if (labels.Length <= 2) return Array.Empty<string>();

        var site = labels.Length - 2;   // the label that is the site's name
        if (labels[^1].Length == 2 && SecondLevel.Contains(labels[^2])) site--;
        return labels.Take(Math.Max(site, 0))
            .Where(l => l.Length > 2 && !SameSiteSubdomains.Contains(l))
            .ToList();
    }

    /// <summary>
    /// The blocked site a browser window's title names, as its normalised host,
    /// or null. Null for every process that is not a browser.
    ///
    /// A site matches when the title holds its whole address ("x.com", and
    /// not as the tail of "netflix.com"), or its name:
    /// <list type="bullet">
    /// <item>a name of its own ("YouTube", "Reddit") as a whole word, so not
    /// "youtuber";</item>
    /// <item>a name that is also an everyday word ("Apple", "Medium") only as
    /// a whole part of the title, where a page puts its site's name;</item>
    /// <item>a one- or two-letter name ("X") only as the last part, as in
    /// "Home / X";</item>
    /// <item>a subdomain (music.youtube.com) only when the title names both
    /// halves ("YouTube Music"), so mail.google.com is Gmail and not every
    /// Google page.</item>
    /// </list>
    /// </summary>
    public static string? Match(string? processName, string? windowTitle, IEnumerable<string> sites)
    {
        if (string.IsNullOrEmpty(processName) || !Browsers.Contains(processName)) return null;

        var title = PageTitle(windowTitle);
        if (title.Length == 0) return null;

        string[]? parts = null;
        foreach (var site in sites)
        {
            var host = Normalize(site);
            if (host is null) continue;

            if (ContainsWhole(title, host, addressLike: true)) return host;

            if (KnownNames.TryGetValue(host, out var known))
            {
                foreach (var name in known)
                    if (NamesSite(title, parts ??= Parts(title), name)) return host;
                continue;
            }

            var keyword = Keyword(host);
            var own = OwnSubdomains(host);
            if (own.Count > 0)
            {
                // Both halves, in either order: "YouTube Music", "Docs - Google".
                if (ContainsWhole(title, keyword) && own.All(label => ContainsWhole(title, label))) return host;
                continue;
            }

            if (NamesSite(title, parts ??= Parts(title), keyword)) return host;
        }
        return null;
    }

    /// <summary>Whether a title names a site that goes by <paramref name="name"/>, by the rules on <see cref="Match"/>.</summary>
    private static bool NamesSite(string title, string[] parts, string name)
    {
        if (name.Length < 3)
            return parts.Length > 0 && string.Equals(parts[^1], name, StringComparison.OrdinalIgnoreCase);
        if (EverydayWords.Contains(name))
            return parts.Any(part => string.Equals(part, name, StringComparison.OrdinalIgnoreCase));
        return ContainsWhole(title, name);
    }

    /// <summary>The parts of a page title, each without its count or its "(country)".</summary>
    private static string[] Parts(string title) =>
        PartSeparator.Split(title)
            .Select(part => PartNoise.Replace(PartNoise.Replace(part.Trim(), ""), "").Trim())
            .Where(part => part.Length > 0)
            .ToArray();

    /// <summary>
    /// Whether <paramref name="text"/> holds <paramref name="word"/> with no
    /// letter or digit against either end. An address may follow a dot
    /// ("music.youtube.com" holds youtube.com) but not a hyphen or a letter
    /// ("netflix.com" does not hold x.com).
    /// </summary>
    private static bool ContainsWhole(string text, string word, bool addressLike = false)
    {
        for (var at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
             at >= 0;
             at = text.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = at + word.Length;
            var before = at == 0 ? ' ' : text[at - 1];
            var after = end >= text.Length ? ' ' : text[end];
            if (char.IsLetterOrDigit(before) || char.IsLetterOrDigit(after)) continue;
            if (addressLike && (before == '-' || after == '-')) continue;
            return true;
        }
        return false;
    }

    /// <summary>
    /// The page's part of a window title: zero-width spaces removed (Edge puts
    /// one inside "Microsoft Edge") and the browser's own name taken off the end.
    /// </summary>
    public static string PageTitle(string? windowTitle)
    {
        var title = (windowTitle ?? "").Replace("​", "").Trim();
        return BrowserSuffix.Replace(title, "").Trim();
    }
}
