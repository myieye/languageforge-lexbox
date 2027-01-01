using MiniLcm.Models;

namespace SyncChecks.Twins;

/// <summary>The texts that steps name, so that a step stays readable and can be printed without surprises.</summary>
public static class TwinTexts
{
    /// <summary>Takes the text away, with its writing system</summary>
    public const string None = "none";

    private static readonly Dictionary<string, string> Plain = new()
    {
        ["a"] = "a", ["b"] = "b", ["ab"] = "ab", ["Ab"] = "Ab", ["abc"] = "abc", ["spaced"] = "a b", ["ba"] = "ba", ["z"] = "z",
        ["empty"] = "",
        ["space"] = " ",
        ["padded"] = " a ",
        ["nbsp"] = "a\u00a0",
        ["tab"] = "a\tb",
        ["line"] = "a\nb",
        ["nfc"] = "\u00e1b",
        ["nfd"] = "a\u0301b",
        ["marks"] = "a\u0323\u0301",
        ["marks2"] = "a\u0301\u0323",
        ["onlymark"] = "\u0301",
        ["rtl"] = "\u0633\u0644\u0627\u0645",
        ["rtlmark"] = "\u200f\u0633a",
        ["thai"] = "\u0e01\u0e32",
        ["cjk"] = "\u8a9e",
        ["astral"] = "\U0001d504b",
        ["zwj"] = "a\u200db",
        ["hyphen"] = "-a",
        ["hyphenend"] = "a-",
        ["star"] = "*a",
        ["equals"] = "=a",
        ["onlyhyphen"] = "-",
        ["percent"] = "%_",
        ["quote"] = "a'\"b",
        ["long"] = string.Concat(Enumerable.Repeat("ab ", 400)).Trim(),
    };

    private static readonly Dictionary<string, Func<WritingSystemId, RichString>> Rich = new()
    {
        ["bold"] = ws => new RichString([new RichSpan { Text = "ab", Ws = ws, Bold = RichTextToggle.On }]),
        ["partbold"] = ws => new RichString([new RichSpan { Text = "a", Ws = ws }, new RichSpan { Text = "b", Ws = ws, Bold = RichTextToggle.On }]),
        ["mixed"] = ws => new RichString([new RichSpan { Text = "a", Ws = ws }, new RichSpan { Text = "b", Ws = ws == "en" ? "pt" : "en" }]),
        ["style"] = ws => new RichString([new RichSpan { Text = "ab", Ws = ws, NamedStyle = "Strong" }]),
        ["samespans"] = ws => new RichString([new RichSpan { Text = "a", Ws = ws }, new RichSpan { Text = "b", Ws = ws }]),
        ["splitmark"] = ws => new RichString([new RichSpan { Text = "a", Ws = ws }, new RichSpan { Text = "\u0301b", Ws = ws, Italic = RichTextToggle.On }]),
        ["emptyspan"] = ws => new RichString([new RichSpan { Text = "ab", Ws = ws }, new RichSpan { Text = "", Ws = ws, Bold = RichTextToggle.On }]),
        ["colour"] = ws => new RichString([new RichSpan { Text = "ab", Ws = ws, ForeColor = System.Drawing.Color.FromArgb(255, 1, 2, 3), FontSize = 12000 }]),
    };

    /// <summary>The ordinary ones, so that words, glosses and searches collide</summary>
    public static readonly string[] Common = ["a", "b", "ab", "Ab", "abc", "ba"];
    public static readonly string[] Nasty = [.. Plain.Keys.Except(Common)];
    /// <summary>Without what always fails, see <see cref="TwinKnownFailures"/></summary>
    public static readonly string[] NastyRich = [.. Rich.Keys.Except(["emptyspan"])];

    /// <summary>Not in the headwords of random plans, because most would stop at a known failure: see <see cref="TwinKnownFailures"/></summary>
    public static readonly string[] NotTrimmedInLinks = ["nbsp", "rtlmark"];

    public static string Text(string name) => Plain.TryGetValue(name, out var text) ? text : Rich[name]("en").GetPlainText();

    public static RichString RichText(string name, WritingSystemId ws) => Rich.TryGetValue(name, out var make) ? make(ws) : new RichString(Plain[name], ws);
}
