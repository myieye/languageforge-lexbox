namespace MiniLcm.Models;

/// <summary>Numbers the senses of an entry like FieldWorks: 1, 1.1, 1.2, 2.</summary>
public static class SenseNumbers
{
    /// <param name="senses">
    /// The senses in the order they are shown. A parent only counts if its subsenses directly follow it. FW Lite can move and delete senses
    /// before FieldWorks' tree is copied again, so any other sense is numbered as a top level sense.
    /// </param>
    public static Dictionary<Guid, string> Of(IEnumerable<Sense> senses)
    {
        var numbers = new Dictionary<Guid, string>();
        var path = new Stack<(Guid Id, string Number, int Children)>();
        var topLevelCount = 0;
        foreach (var sense in senses)
        {
            while (path.Count > 0 && path.Peek().Id != sense.ParentSenseId) path.Pop();
            string number;
            if (path.TryPop(out var parent))
            {
                path.Push(parent with { Children = parent.Children + 1 });
                number = $"{parent.Number}.{parent.Children + 1}";
            }
            else
            {
                number = $"{++topLevelCount}";
            }
            numbers[sense.Id] = number;
            path.Push((sense.Id, number, 0));
        }
        return numbers;
    }
}
