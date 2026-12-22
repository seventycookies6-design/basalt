namespace FlowShield.Models;

/// <summary>
/// The "What moved?" line under a sprint's summary, as a rule.
///
/// In a cycle the next sprint starts by itself, and it used to take the card
/// away with whatever was being typed in it (overhaul item 7b). What was typed
/// is now kept with the sprint it was about. This decides what counts as
/// typed, so it can be tested without a window.
/// </summary>
public static class JournalNote
{
    /// <summary>
    /// The note to keep when the card closes by itself: the text, trimmed, or
    /// null when the box holds nothing but spaces. An empty box is not a note,
    /// and must not replace one saved earlier.
    /// </summary>
    public static string? KeptWhenTheCardCloses(bool cardVisible, string? typed)
    {
        if (!cardVisible) return null;
        var note = (typed ?? "").Trim();
        return note.Length == 0 ? null : note;
    }

    /// <summary>The toast when a note was kept that way.</summary>
    public const string KeptToast = "Your note was saved with the last sprint.";
}
