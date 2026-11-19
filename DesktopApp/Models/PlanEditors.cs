namespace FlowShield.Models;

/// <summary>The inline editors on Plans: a blocklist, the sleep window, a schedule, a template.</summary>
public enum PlanEditor { Blocklist, Sleep, Schedule, Template }

/// <summary>
/// The rules Plans' four inline editors share (overhaul item 29), kept out of
/// the view models so tier 1 can run them: when Rename has something to do,
/// why Save is disabled, which editors close when another opens, and where
/// the page scrolls so an opened editor is not cut off under its card's header.
/// </summary>
public static class PlanEditors
{
    /// <summary>Under a disabled Save schedule when no day is chosen.</summary>
    public const string PickADay = "Pick at least one day";

    /// <summary>Under a disabled Save schedule when there is no template to start.</summary>
    public const string MakeATemplateFirst = "Make a template first";

    /// <summary>Under a disabled Save template when the name is empty.</summary>
    public const string NameTheTemplate = "Give the template a name";

    /// <summary>
    /// Whether Rename has anything to do. The name field holds the open
    /// blocklist's own name, so Rename waits until the text is a name and is
    /// not the one it already has. Compared after the same cleaning a rename
    /// applies, so trailing spaces alone are not a change.
    /// </summary>
    public static bool CanRename(string? typed, string? currentName)
    {
        if (string.IsNullOrWhiteSpace(typed)) return false;
        return AppSettings.CleanProfileName(typed) != (currentName ?? "");
    }

    /// <summary>Why Save schedule is disabled, or empty when it can save.</summary>
    public static string ScheduleSaveReason(bool hasTemplate, int daysChosen)
    {
        if (!hasTemplate) return MakeATemplateFirst;
        return daysChosen > 0 ? "" : PickADay;
    }

    /// <summary>Why Save template is disabled, or empty when it can save.</summary>
    public static string TemplateSaveReason(string? name) =>
        string.IsNullOrWhiteSpace(name) ? NameTheTemplate : "";

    /// <summary>
    /// One inline editor at a time: opening one closes every other that is
    /// open. They close as Cancel closes them, saving nothing; a blocklist's
    /// edits have applied already, so it has nothing to lose.
    /// </summary>
    public static IReadOnlyList<PlanEditor> ToClose(PlanEditor opening, IEnumerable<PlanEditor> open) =>
        open.Where(e => e != opening).Distinct().ToList();

    /// <summary>How much of a card above its editor is brought into view with it: the header and a row.</summary>
    public const double LeadShown = 120;

    /// <summary>The gap left above an editor that opens far down its card.</summary>
    public const double TopGap = 12;

    /// <summary>
    /// Where the page should scroll when an editor opens. All positions are
    /// in the page's own coordinates (0 is the top of the scrolled content).
    ///
    /// The plain "bring into view" put a tall editor's first pixel at the top
    /// of the page, which cut its card's header in half. Instead: when the
    /// card's top down to the editor's bottom fits, show all of it with the
    /// least movement. When it does not fit, start from the card's top if the
    /// editor sits just under the header, and otherwise from a little above
    /// the editor, so the name field is never hidden and nothing is half cut.
    /// </summary>
    public static double ScrollOffsetFor(double offset, double viewport, double cardTop,
                                         double editorTop, double editorHeight)
    {
        var editorBottom = editorTop + editorHeight;
        double wanted;
        if (editorBottom - cardTop <= viewport)
        {
            if (cardTop < offset) wanted = cardTop;
            else if (editorBottom > offset + viewport) wanted = editorBottom - viewport;
            else wanted = offset;
        }
        else
        {
            wanted = editorTop - cardTop <= LeadShown ? cardTop : editorTop - TopGap;
        }
        return Math.Max(0, wanted);
    }
}
