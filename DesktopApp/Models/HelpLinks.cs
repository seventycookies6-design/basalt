namespace FlowShield.Models;

/// <summary>
/// How to write to us (Roadmap 4.3, #400). The help page itself is
/// <see cref="AppAddresses.SupportPage"/>, shared with the error dialog.
/// </summary>
public static class HelpLinks
{
    /// <summary>
    /// The address customers can write to, chosen by the owner (Keenan). The
    /// Get help card shows it with a Copy button, or no row at all if this is
    /// null. The site gives the same address in legal.html, support.html and
    /// config.js, so change them together.
    /// </summary>
    public const string? SupportEmail = "basaltbrand@gmail.com";

    /// <summary>True only once <see cref="SupportEmail"/> holds a real address.</summary>
    public static bool HasSupportEmail => !string.IsNullOrWhiteSpace(SupportEmail);
}
