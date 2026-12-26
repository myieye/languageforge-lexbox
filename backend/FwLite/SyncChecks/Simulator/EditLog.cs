using System.Collections.Immutable;

namespace SyncChecks.Simulator;

public enum App { Flex, FwLite }

/// <summary>One value of the project: a property of an object, in one writing system if it has several.</summary>
/// <param name="Object">The class of the object and what tells it apart, such as <c>LexEntry 3</c></param>
/// <param name="Name">The property. The object that owns this one counts as a property too, so that a move is an edit like any other.</param>
public record Field(string Object, string Name, string? WritingSystem = null)
{
    public const string Owner = "(owner)";

    /// <summary>What a finding says is affected.</summary>
    public string Subject => $"{ClassOf(Object)}.{Name}";

    public static string ClassOf(string name) => name.Split(' ')[0];
}

/// <summary>Something a user did, and all that was on their device when they did it.</summary>
/// <param name="Known">Numbers of the earlier edits that had reached the author</param>
public abstract record Edit(int Number, string Author, App App, ImmutableHashSet<int> Known);

public record ValueEdit(int Number, string Author, App App, ImmutableHashSet<int> Known, Field Field, string? Value) : Edit(Number, Author, App, Known);

public record Creation(int Number, string Author, App App, ImmutableHashSet<int> Known, string Object) : Edit(Number, Author, App, Known);

/// <param name="Contents">What was in the object when the author deleted it, which goes with it</param>
public record Deletion(int Number, string Author, App App, ImmutableHashSet<int> Known, string Object, IReadOnlyList<string> Contents) : Edit(Number, Author, App, Known);

/// <summary>Deletes an entry whose senses have moved to another one. What else was in it is there too, where the oracle doesn't look.</summary>
public record Merge(int Number, string Author, App App, ImmutableHashSet<int> Known, string Object, string Into) : Deletion(Number, Author, App, Known, Object, []);

/// <param name="Order">The whole list as the author then saw it</param>
public record Reorder(int Number, string Author, App App, ImmutableHashSet<int> Known, string List, string Item, IReadOnlyList<string> Order) : Edit(Number, Author, App, Known);

/// <summary>
/// Who edited what, and which edits have reached which place. The scenario keeps it and never asks the product,
/// so a sync that loses an edit can't make it look as if nobody knew of the edit.
/// </summary>
public class EditLog
{
    private readonly List<Edit> _edits = [];
    private readonly Dictionary<string, ImmutableHashSet<int>> _reached = [];

    public IReadOnlyList<Edit> Edits => _edits;

    /// <summary>Logs an edit and makes up the text for it, which is unique, so that it can be traced to the edit wherever it turns up.</summary>
    public string EnterText(string author, App app, Field field)
    {
        var text = NextText(author);
        SetValue(author, app, field, text);
        return text;
    }

    /// <summary>The text that <see cref="EnterText"/> will make up next.</summary>
    public string NextText(string author) => $"e{NextNumber} by {author}";

    /// <summary>For values that can't be unique: clearing a field, or moving an object to another owner.</summary>
    public void SetValue(string author, App app, Field field, string? value) => Add(new ValueEdit(NextNumber, author, app, Reached(author), field, value));

    public void Create(string author, App app, string createdObject) => Add(new Creation(NextNumber, author, app, Reached(author), createdObject));

    public void Delete(string author, App app, string deletedObject, params IReadOnlyList<string> contents) =>
        Add(new Deletion(NextNumber, author, app, Reached(author), deletedObject, contents));

    /// <summary>Log the new owner of the senses first.</summary>
    public void Merge(string author, App app, string mergedObject, string into) => Add(new Merge(NextNumber, author, app, Reached(author), mergedObject, into));

    public void Reorder(string author, App app, string list, string item, IReadOnlyList<string> order) =>
        Add(new Reorder(NextNumber, author, app, Reached(author), list, item, order));

    /// <summary>Two places have completely synced, so each now has what either had. Only call it when they really have.</summary>
    public void Synced(string place, string otherPlace) => _reached[place] = _reached[otherPlace] = Reached(place).Union(Reached(otherPlace));

    /// <summary>One place has completely received what another has, but not the other way round.</summary>
    public void Received(string place, string from) => _reached[place] = Reached(place).Union(Reached(from));

    public ImmutableHashSet<int> Reached(string place) => _reached.GetValueOrDefault(place, []);

    /// <summary>The history as one place knows it. That is what has to be there now, whatever is still on its way.</summary>
    public EditLog KnownTo(string place)
    {
        var log = new EditLog();
        var reached = Reached(place);
        log._edits.AddRange(_edits.Where(edit => reached.Contains(edit.Number)));
        return log;
    }

    private int NextNumber => _edits.Count + 1;

    private void Add(Edit edit)
    {
        _edits.Add(edit);
        _reached[edit.Author] = edit.Known.Add(edit.Number);
    }
}
