using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace FlowShield.Models;

public enum FeedbackKind { Bug, Feature }

public enum FeedbackOutcome { Sent, Unreachable, TimedOut, Unavailable, TooMany, Failed }

/// <summary>
/// Everything a report carries to <c>POST /feedback</c>, and nothing else. A
/// new field here is new data leaving the PC: it goes in the privacy policy and
/// in the dialog's own words in the same change.
/// </summary>
public sealed record FeedbackPayload(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("diagnostics")] string Diagnostics,
    [property: JsonPropertyName("appVersion")] string AppVersion,
    [property: JsonPropertyName("windowsVersion")] string WindowsVersion);

/// <summary>
/// The report being written (#480). Held in memory only, so closing the dialog
/// keeps it and quitting Basalt drops it. The reply email starts empty and
/// diagnostics start off; neither is ever filled in for the customer.
/// </summary>
public sealed class FeedbackDraft
{
    // The server's limits (Server/feedback.js).
    public const int MaxDescription = 4000;
    public const int MaxEmail = 254;

    /// <summary>Short enough to fit a GitHub issue whole, so what was read is what arrives.</summary>
    public const int MaxDiagnostics = 55_000;

    private static readonly Regex EmailShape = new(@"^[^\s@]+@[^\s@]+\.[^\s@]+$", RegexOptions.Compiled);

    private string? _id;
    private string? _idFor;

    public FeedbackKind Kind { get; set; } = FeedbackKind.Bug;
    public string Description { get; set; } = "";
    public string Email { get; set; } = "";
    public bool IncludeDiagnostics { get; set; }

    /// <summary>The bundle as the customer can read it; sent only while <see cref="IncludeDiagnostics"/> is on.</summary>
    public string Diagnostics { get; set; } = "";

    /// <summary>What stops this from being sent, or null.</summary>
    public string? Problem()
    {
        if (string.IsNullOrWhiteSpace(Description))
            return Kind == FeedbackKind.Bug ? "Write what happened first." : "Write what you would like first.";
        var email = Email.Trim();
        return email.Length > 0 && !EmailShape.IsMatch(email)
            ? "That reply email doesn't look complete. Fix it or leave it empty."
            : null;
    }

    /// <summary>
    /// What Send posts. Pressing Send again on the same report keeps its id, so
    /// a retry after a slow answer isn't filed twice; changing anything makes
    /// it a new report.
    /// </summary>
    public FeedbackPayload Payload(string appVersion, string windowsVersion)
    {
        var kind = Kind == FeedbackKind.Bug ? "bug" : "feature";
        var description = Description.Trim();
        var email = Email.Trim();
        var diagnostics = IncludeDiagnostics ? Fit(Diagnostics) : "";
        var content = string.Join('\0', kind, description, email, diagnostics);
        if (_id is null || _idFor != content)
        {
            _id = Guid.NewGuid().ToString("N");
            _idFor = content;
        }
        return new FeedbackPayload(_id, kind, description, email, diagnostics, appVersion, windowsVersion);
    }

    /// <summary>The report as text to paste into an email, when sending didn't work.</summary>
    public string CopyText(string appVersion, string windowsVersion)
    {
        var p = Payload(appVersion, windowsVersion);
        var text = $"Basalt {(Kind == FeedbackKind.Bug ? "bug report" : "feature request")}\n"
                   + $"Basalt {appVersion}, {windowsVersion}\n"
                   + (p.Email.Length > 0 ? $"Reply to: {p.Email}\n" : "")
                   + $"\n{p.Description}\n";
        return p.Diagnostics.Length > 0 ? $"{text}\n{p.Diagnostics}" : text;
    }

    /// <summary>After a report is sent. The kind stays.</summary>
    public void Clear()
    {
        Description = Email = Diagnostics = "";
        IncludeDiagnostics = false;
        _id = _idFor = null;
    }

    /// <summary>A bundle too long to send loses its middle: the top names the PC, the end holds the newest lines.</summary>
    public static string Fit(string text)
    {
        if (text.Length <= MaxDiagnostics) return text;
        const string cut = "\n\n[... cut to keep the report short ...]\n\n";
        var head = (MaxDiagnostics - cut.Length) * 3 / 10;
        return text[..head] + cut + text[^(MaxDiagnostics - cut.Length - head)..];
    }
}

/// <summary>What a send answered, and what to say about it.</summary>
public static class FeedbackCopy
{
    /// <summary>The server may be asleep: one long wait, so a cold start isn't called a failure.</summary>
    public const double TimeoutSeconds = 90;

    /// <summary>
    /// <paramref name="received"/> is the server's own "received": a 200 from a
    /// hotel's sign-in page is not a sent report. 404 is a server older than
    /// this app; 503 one with feedback not set up.
    /// </summary>
    public static FeedbackOutcome OutcomeFor(int status, bool received) => status switch
    {
        >= 200 and < 300 when received => FeedbackOutcome.Sent,
        404 or 503 => FeedbackOutcome.Unavailable,
        429 => FeedbackOutcome.TooMany,
        _ => FeedbackOutcome.Failed,
    };

    public static string MessageFor(FeedbackOutcome outcome) => outcome switch
    {
        FeedbackOutcome.Sent => "Sent. Thank you.",
        FeedbackOutcome.Unreachable =>
            "Basalt couldn't reach its server. Your report is still here. Check your internet connection "
            + "and try again, or copy it and email it to us.",
        FeedbackOutcome.TimedOut =>
            "The server didn't answer in time. Your report is still here. Try again in a minute, "
            + "or copy it and email it to us.",
        FeedbackOutcome.Unavailable =>
            "Sending from the app isn't available right now. Your report is still here: copy it and email it to us.",
        FeedbackOutcome.TooMany =>
            "Too many reports have come in just now. Yours is still here. Try later, or copy it and email it to us.",
        _ => "Basalt couldn't send it. Your report is still here. Try again, or copy it and email it to us.",
    };
}
