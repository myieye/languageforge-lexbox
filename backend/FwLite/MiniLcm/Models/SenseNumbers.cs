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
        Sense[] list = [..senses];
        var indexes = new Dictionary<Guid, int>();
        for (var i = 0; i < list.Length; i++) indexes[list[i].Id] = i;
        for (var i = 0; i < list.Length; i++)
        {
            var sense = list[i];
            var parentId = sense.ParentSenseId is { } id && !indexes.ContainsKey(id) ? ParentOfNext(i) : sense.ParentSenseId;
            while (path.Count > 0 && path.Peek().Id != parentId) path.Pop();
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

        // FieldWorks gives the subsenses of a deleted sense to the one above it. FW Lite can only tell which one that is from what follows.
        Guid? ParentOfNext(int index)
        {
            for (var i = index + 1; i < list.Length; i++)
            {
                if (list[i].ParentSenseId is not { } parentId) return null;
                if (!indexes.TryGetValue(parentId, out var parent)) continue;
                if (parent >= i) return null;
                if (parent < index) return parentId;
            }
            return null;
        }
    }
}
