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
        ["Homographs, one without a morph type"] = ["add e5, lexeme seh ab, morph Unknown", "add e8, lexeme seh ab, morph Suffix"],
        ["Link that a merge dropped comes back"] = ["add e4", "add e5, sense s4", "move s4 to e4", "link s4 to e5", "merge e5 into e4", "add e6", "move s4 to e6"],
        ["Semantic domain added twice"] = ["add e4, sense s4", "put d2 on s4, alone", "again"],
        ["Part of speech set twice"] = ["add e4, sense s4", "set pos of s4 to p1, alone", "again"],
        ["Semantic domain taken off twice"] = ["add e4, sense s4", "put d1 on s4", "take d1 off s4, alone", "again"],
        ["Caption with an empty text"] = ["add e4, sense s4", "add c4 to s4, caption en empty"],
        ["Name of only a space"] = ["add v4, name en space", "add p4, name en space", "reopen"],
        ["Formatted text of only a space"] = ["add e4, note en space", "reopen"],
        ["Custom text of only a space"] = ["add e4", "set single pt of e4 to space", "set plain en of e4 to space", "reopen"],
        ["Text of only a space"] = ["add e4, lexeme seh space", "reopen"],
        ["Texts without text, as patches"] = ["add e4, lexeme seh a, sense s4", "set lexeme seh of e4 to space, as patch", "set lexeme seh of e4 to space, as patch", "set gloss pt of s4 to empty, as patch", "set note en of e4 to empty, as patch", "reopen"],
        ["Custom texts merged"] = ["add e4", "add e5", "set single pt of e4 to ab", "set single pt of e5 to a", "merge e4 into e5"],
        ["Complex form type added twice"] = ["add e4", "put t2 on e4, alone", "again"],
        ["Complex form type taken off twice"] = ["add e4", "put t1 on e4", "take t1 off e4, alone", "again"],
        ["Word with an allomorph merged"] = ["add e4, lexeme seh a", "add e5, lexeme seh abc", "add e6", "allomorph seh a on e5", "merge e5 into e6"],
        ["Homographs after another default writing system"] = ["add e4, lexeme seh a", "add e5, lexeme seh a", "ws move ar Vernacular before seh", "set morph of e5 to BoundStem"],
        ["Link with its place twice"] = ["add e4", "add e5", "link e4 to e5, alone, with its place", "again"],
        ["Complex form type taken off and undone"] = ["add e4", "put t1 on e4", "put t2 on e4", "take t1 off e4", "undo"],
        ["Order of complex forms"] = ["add e4", "add e5, sense s4", "add e6, sense s5", "link s4 to e4", "add e10, lexeme ar onlymark", "link s4 to e10 & link s5 to e10"],
        ["Component twice after merges"] = ["add e4", "add e5, in e4", "add e6, component e5", "merge e4 into e6"],
        ["Former root undone"] = ["add e4, morph BoundRoot", "add e7", "link e7 to e4", "undo"],
        ["Writing system in both lists"] = ["ws add de Vernacular", "ws add de Analysis", "ws rename de Vernacular to b"],
        ["Vernacular writing system in both lists"] = ["ws add de Analysis", "ws add de Vernacular", "ws rename de Analysis to abc"],
        ["Link placed twice"] = ["add e4, sense s5", "add e5", "add e7", "link e5 to e7", "link s5 to e7, alone, with its place", "again"],
        ["Order by relevance with a line break"] = ["add e5, lexeme seh astral", "add e6, lexeme seh line", "find b, by relevance"],
        ["Homographs in another order after a merge"] = ["add e4, citation seh Ab", "add e5, citation seh abc", "add e6, lexeme seh Ab", "merge e5 into e4"],
        ["Link and its type undone"] = ["add e4", "add e5", "link e4 to e5", "undo"],
        ["Homograph undone"] = ["add e4, lexeme seh ab", "add e5, lexeme seh ab", "set lexeme seh of e5 to b", "undo"],
        ["Homographs without text"] = ["add e5, lexeme seh a", "add e6, lexeme seh ab", "set lexeme seh of e5 to none", "set lexeme seh of e6 to none, as patch"],
        ["Merge undone"] = ["add e4, lexeme seh ab, sense s4", "add e5, lexeme seh b, sense s5", "link e4 to e5", "add e6", "link e5 to e6", "merge e4 into e5", "undo"],
        ["Every kind of thing, closed and opened"] = ["add e4, lexeme seh ab, sense s4", "add x4 to s4, sentence seh bold", "add l101 to x4, text en a", "add c4 to s4, caption en b",
            "set plain en of s4 to ab", "set single pt of e4 to b", "allomorph seh ba on e4", "reversal r4 en ab of s4", "ws move pt Analysis before en", "add e5", "move s4 to e5", "reopen", "merge e5 into e4", "reopen"],
        ["Publication added twice"] = ["add e4", "put b1 on e4, alone", "again"],
        ["Publication taken off twice"] = ["add e4", "put b1 on e4", "take b1 off e4, alone", "again"],
        ["Reference with an empty text"] = ["add e4", "add s4 to e4", "add x5 to s4", "set reference en of x5 to empty"],
        ["Only the formatting changed"] = ["add e4, note en ab", "set note en of e4 to bold", "set note en of e4 to ab", "set note en of e4 to partbold, as patch"],
        ["Text taken away"] = ["add e4, note en ab, sense s4", "set definition en of s4 to ab", "set definition en of s4 to none", "set note en of e4 to none, as patch"],
    };
}
