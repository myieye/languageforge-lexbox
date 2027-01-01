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
    };
}
