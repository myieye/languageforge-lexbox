namespace SyncChecks.Twins;

/// <summary>
/// The objects of a plan. Ids follow from the names, so that a step means the same when others before it are taken away, and is the same on both sides:
/// e entry, s sense, x example sentence, p part of speech, d semantic domain, t complex form type, b publication, v variant type, c picture.
/// </summary>
public static class TwinObjects
{
    public static Guid Id(string name) => new($"{(int)name[0]:x8}-0000-4000-8000-{int.Parse(name[1..]):D12}");

    /// <summary>Null for something that no plan made</summary>
    public static string? Name(Guid id)
    {
        var text = id.ToString();
        return text[8..24] == "-0000-4000-8000-" && text.StartsWith("000000") ? $"{(char)Convert.ToInt32(text[..8], 16)}{int.Parse(text[24..])}" : null;
    }
}
