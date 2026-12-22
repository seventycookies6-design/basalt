namespace FlowShield.Models;

/// <summary>
/// How to write to us (Roadmap 4.3, #400). The help page itself is
/// <see cref="AppAddresses.SupportPage"/>, shared with the error dialog.
/// </summary>
public static class HelpLinks
{
    /// <summary>
    /// The address customers can write to. Null until the owner (Keenan)
    /// chooses a real one (#400): nothing is shown or shipped in its place,
    /// and never a placeholder. Set it here and the Get help card shows it
    /// with a Copy button; no other change is needed.
    /// </summary>
    public const string? SupportEmail = null;

    /// <summary>True only once <see cref="SupportEmail"/> holds a real address.</summary>
    public static bool HasSupportEmail => !string.IsNullOrWhiteSpace(SupportEmail);
}
