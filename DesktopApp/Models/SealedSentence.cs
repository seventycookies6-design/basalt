namespace FlowShield.Models;

/// <summary>
/// The sentence a Sealed sprint asks for before it can be ended early
/// (overhaul item 22).
///
/// It used to be the same three words every time, "end my sprint", printed in
/// the panel they were typed into: learned once, typed without looking, or
/// pasted. Now each time the end panel opens it shows a new sentence of eight
/// plain words, such as "the quiet river rests gently beside the garden", and
/// the box it is typed into refuses paste. The words mean nothing; the point
/// is forty-odd keystrokes that have to be read first.
///
/// The words are common, lower-case and calm, with one spelling each (no
/// "grey"), no hyphens or apostrophes, and none that could read as a remark
/// about the person typing them: nothing about being late, slow, lost or
/// giving up. Pure: the caller supplies the Random.
/// </summary>
public static class SealedSentence
{
    public static readonly string[] Adjectives =
    {
        "quiet", "pale", "small", "green", "warm", "round", "clear", "soft",
        "wide", "cool", "tall", "light", "open", "bright", "gentle", "calm",
    };

    public static readonly string[] Nouns =
    {
        "river", "garden", "window", "stone", "cloud", "meadow", "lantern", "bridge",
        "forest", "candle", "pebble", "orchard", "valley", "feather", "kettle", "island",
        "blanket", "basket", "ladder", "sparrow", "willow", "pond", "hill", "path",
        "lamp", "field", "maple", "cedar", "fern", "brook", "shore", "moss",
    };

    public static readonly string[] Verbs =
    {
        "rests", "settles", "glows", "floats", "leans", "stands",
        "turns", "hums", "sways", "shines", "rises", "grows",
    };

    public static readonly string[] Adverbs =
    {
        "gently", "softly", "quietly", "calmly", "evenly", "steadily", "lightly",
    };

    public static readonly string[] Places =
    {
        "beside", "near", "under", "behind", "beyond", "above", "below", "past",
    };

    /// <summary>The word that starts the sentence and its last two words.</summary>
    public const string Article = "the";

    /// <summary>How many words every sentence has.</summary>
    public const int WordCount = 8;

    /// <summary>Every word a sentence can contain.</summary>
    public static IEnumerable<string> AllWords =>
        new[] { Article }.Concat(Adjectives).Concat(Nouns).Concat(Verbs).Concat(Adverbs).Concat(Places);

    /// <summary>
    /// A new sentence: "the {adjective} {noun} {verb} {adverb} {place} the
    /// {noun}", the two nouns different. Never the same as
    /// <paramref name="previous"/>, so opening the panel twice in a row
    /// cannot show the sentence that was just read.
    /// </summary>
    public static string Generate(Random random, string? previous = null)
    {
        while (true)
        {
            var first = Pick(random, Nouns);
            string second;
            do second = Pick(random, Nouns); while (second == first);

            var sentence = string.Join(' ', Article, Pick(random, Adjectives), first,
                Pick(random, Verbs), Pick(random, Adverbs), Pick(random, Places), Article, second);
            if (!string.Equals(sentence, previous, StringComparison.Ordinal)) return sentence;
        }
    }

    private static string Pick(Random random, string[] words) => words[random.Next(words.Length)];
}
