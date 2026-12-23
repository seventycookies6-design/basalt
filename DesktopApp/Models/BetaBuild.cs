namespace FlowShield.Models;

/// <summary>
/// The one switch for the beta (#480). On, "Send feedback" sits in the sidebar
/// on every page (and in the error dialog). Off, for the full release, it is
/// only under Settings → Get help, which has it either way. Nothing else
/// decides where it shows.
/// </summary>
public static class BetaBuild
{
    // A property, not a const, so turning it off leaves no "unreachable code".
    public static bool IsOn => true;
}
