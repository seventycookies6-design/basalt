namespace FlowShield.Models;

/// <summary>
/// The one source for each shield's promise and "best for" wording (launch
/// checklist F1). Today, first run and the tests all read from here, so the
/// app's two surfaces and the website's shield section can't drift apart.
/// The scenarios mirror Website/index.html's "Three levels of resistance".
/// </summary>
public static class ShieldCopy
{
    /// <summary>Keeps to what AppBlockerService actually does at each level.</summary>
    public static string Promise(ShieldLevel level) => level switch
    {
        ShieldLevel.Soft => "Notes distractions and nudges you.",
        ShieldLevel.Firm => "Closes blocked apps.",
        _ => "Closes apps and locks the list until the sprint ends.",
    };

    /// <summary>
    /// What ending a Sealed sprint early costs, said before Start (overhaul
    /// item 22): "Ending a Sealed sprint early takes a 60-second wait and a
    /// typed sentence." The wait is the real one for this person today
    /// (<see cref="EndSprintPolicy.SealedWait"/>); when it has grown past its
    /// thirty seconds, a second sentence says what makes it grow.
    /// </summary>
    public static string SealedCost(TimeSpan wait, bool grown)
    {
        var line = $"Ending a Sealed sprint early takes {WaitWords(wait)} wait and a typed sentence.";
        return grown
            ? line + " The wait grows with each sprint ended early in the last 7 days."
            : line;
    }

    /// <summary>"a 30-second", "a 2-minute", "an 8-second".</summary>
    private static string WaitWords(TimeSpan wait)
    {
        var seconds = Math.Max((int)Math.Round(wait.TotalSeconds), 0);
        var (number, unit) = seconds >= 120 && seconds % 60 == 0
            ? (seconds / 60, "minute")
            : (seconds, "second");
        var article = number is 8 or 11 or 18 or (>= 80 and < 90) ? "an" : "a";
        return $"{article} {number}-{unit}";
    }

    public static string BestFor(ShieldLevel level) => level switch
    {
        ShieldLevel.Soft => "Best for classes or light work.",
        ShieldLevel.Firm => "Best for homework.",
        _ => "Best for exams and deep work.",
    };
}
