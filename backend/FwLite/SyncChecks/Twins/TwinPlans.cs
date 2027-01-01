namespace SyncChecks.Twins;

/// <summary>Plans that found something, as short as they can be. The README says what the steps mean.</summary>
public static class TwinPlans
{
    public static readonly IReadOnlyDictionary<string, string[]> All = new Dictionary<string, string[]>
    {
        ["Link to an entry without text"] = ["add e4", "add e5, in e4"],
        ["Semantic domains taken away"] = ["add e4, sense s4", "put d1 on s4", "put d2 on s4", "take d1 off s4", "put d3 on s4"],
        ["Complex form types merged"] = ["add e5", "add e6", "put t1 on e5", "put t2 on e6", "merge e5 into e6"],
        ["Non-breaking space at the end of a headword"] = ["add e4, lexeme seh nbsp", "add e5", "link e4 to e5"],
        ["Empty text after the last one"] = ["add e5, note en emptyspan"],
        // Only failed in a project in which liblcm had undone edits, and is right
        ["Headwords of two words taken away"] = ["add e4, lexeme seh a", "set lexeme seh of e4 to none", "add e5, lexeme seh a", "set lexeme seh of e5 to none"],
        ["Word without a morph type merged"] = ["add e4", "add e5, morph Unknown", "merge e4 into e5"],
        ["Reference with an empty text"] = ["add e4", "add s4 to e4", "add x5 to s4", "set reference en of x5 to empty"],
        ["Only the formatting changed"] = ["add e4, note en ab", "set note en of e4 to bold", "set note en of e4 to ab", "set note en of e4 to partbold, as patch"],
        ["Text taken away"] = ["add e4, note en ab, sense s4", "set definition en of s4 to ab", "set definition en of s4 to none", "set note en of e4 to none, as patch"],
    };
}
