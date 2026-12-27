using System.Reflection;
using SIL.Harmony.Changes;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// An app can't read a value that was added to a fixed list after it was released. It keeps the change and applies it
/// after its update, but only when a new model version tells it to.
/// </summary>
public class FixedListsInChangesTests
{
    /// <summary>
    /// If a list got a new value, add a model version that names every change type below that has the list. Without the version,
    /// every app that isn't updated stops syncing; a type that isn't named is never applied there. FwHeadless doesn't
    /// merge such a project until it knows the value, so deploy it before the apps. Then accept the new snapshot.
    /// Removing or renaming a value isn't possible: it's in the changes that people have.
    /// </summary>
    [Fact]
    [Trait("Category", "Verified")]
    public async Task ANewValueNeedsAModelVersion()
    {
        var lists = LcmCrdtKernel.AllRegisteredChanges().ToDictionary(c => c.Discriminator, c => EnumsIn(c.Type));

        await Verify(new
        {
            Lists = lists.Values.SelectMany(l => l).Distinct().OrderBy(e => e.Name, StringComparer.Ordinal)
                .ToDictionary(e => e.Name, e => string.Join(", ", Enum.GetNames(e))),
            ChangeTypes = lists.Where(c => c.Value.Count > 0).OrderBy(c => c.Key, StringComparer.Ordinal)
                .ToDictionary(c => c.Key, c => string.Join(", ", c.Value.Select(e => e.Name).Order(StringComparer.Ordinal)))
        });
    }

    private static HashSet<Type> EnumsIn(Type changeType)
    {
        HashSet<Type> enums = [];
        HashSet<Type> seen = [];
        Queue<Type> queue = new([changeType]);
        while (queue.TryDequeue(out var type))
        {
            if (!seen.Add(type)) continue;
            if (type.IsEnum) enums.Add(type);
            if (type.GetElementType() is { } element) queue.Enqueue(element);
            // also what a patch document is for: it can hold everything that its entity does
            if (!type.IsAssignableTo(typeof(IChange)))
            {
                foreach (var argument in type.GetInterfaces().Append(type).SelectMany(t => t.GetGenericArguments())) queue.Enqueue(argument);
            }
            if (type.Namespace?.StartsWith("System") == true) continue;
            if (type.BaseType is { } baseType) queue.Enqueue(baseType);
            const BindingFlags members = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (var property in type.GetProperties(members)) queue.Enqueue(property.PropertyType);
            foreach (var field in type.GetFields(members)) queue.Enqueue(field.FieldType);
        }
        return enums;
    }
}
