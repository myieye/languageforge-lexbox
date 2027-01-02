using System.Collections;
using System.Reflection;
using LcmCrdt.Tests.Changes;
using MiniLcm.Media;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;
using SIL.Harmony.Resource;

namespace LcmCrdt.Tests;

/// <summary>
/// An object has to report what it points at in <see cref="IObjectWithId.GetReferences"/>, and let go of it in
/// <see cref="IObjectWithId.RemoveReference"/>. Otherwise it goes on pointing at something that was deleted.
/// The references are stored in every snapshot: a change of them needs a model version that regenerates the snapshots.
/// </summary>
public class ReferencesTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{
    private const string OwnId = "its own id, or that of a part of it";
    private const string FilledWhenRead = "not stored here: the other object points at this one";
    private const string ByValue = "a code and not an id, and data can have codes that the project doesn't";
    private const string History = "only for replaying history, where the other object may be deleted";
    private const string File = "files aren't deleted with DeleteChange, and a missing one is shown as missing";

    /// <summary>
    /// What points at something and isn't reported, or not only, with the reason. A property that isn't here has to be reported.
    /// </summary>
    private static readonly Dictionary<string, string> NotReported = new()
    {
        ["Entry.Senses"] = FilledWhenRead,
        ["Entry.Components"] = FilledWhenRead,
        ["Entry.ComplexForms"] = FilledWhenRead,
        ["Entry.MorphType"] = ByValue,
        ["Entry.VariantOf"] = FilledWhenRead,
        ["Entry.Variants"] = FilledWhenRead,
        ["ReversalEntry.WritingSystem"] = ByValue,
        ["ReversalEntry.ParentId"] = "kept for when the parent is restored, readers get null until then",
        ["ReversalEntry.SenseIds"] = "kept for when a sense is restored, readers don't get those of deleted ones",
        ["ReversalEntry.PartOfSpeechId"] = "normally from the list of the index, which isn't here",
        ["Entry.Merged.IntoId"] = History,
        ["Entry.Merged.CommitId"] = History,
        ["Entry.Merged.Moved.Id"] = History,
        ["Entry.FromMerged"] = History,
        ["Entry.MergedHere"] = History,
        ["Sense.Merged.IntoId"] = History,
        ["Sense.Merged.CommitId"] = History,
        ["Sense.Merged.Moved.Id"] = History,
        ["Sense.FromMerged"] = History,
        ["Sense.MergedHere"] = History,
        ["ComplexFormComponent.FollowedSenseFrom"] = History,
        ["Sense.ParentSenseId"] = "kept for when the parent is restored, it only counts while the subsense follows its parent",
        ["Sense.ExampleSentences"] = FilledWhenRead,
        ["Sense.Pictures.Id"] = OwnId,
        ["Sense.Pictures.MediaUri"] = File,
        ["ExampleSentence.Translations.Id"] = OwnId,
        ["CommentThread.SubjectId"] = "the thread would be deleted with its subject, and stay deleted when that is restored",
        ["CommentThread.AuthorId"] = "a user of Lexbox",
        ["CommentThread.Comments"] = FilledWhenRead,
        ["UserComment.PreviousCommentId"] = "the comment before it may be deleted, the answer stays",
        ["UserComment.AuthorId"] = "a user of Lexbox",
        ["ReviewMark.EntryId"] = "kept for when the word is restored",
        ["ReviewMark.Seen"] = History,
        ["ReviewMark.CommitId"] = History,
        ["ReviewMark.AuthorId"] = "a user of Lexbox",
        ["CustomFieldDefinition.ListId"] = "a list in FieldWorks, which isn't an object here",
        ["CustomView.EntryFields.FieldId"] = "a fixed name of a field",
        ["CustomView.SenseFields.FieldId"] = "a fixed name of a field",
        ["CustomView.ExampleFields.FieldId"] = "a fixed name of a field",
        ["CustomView.Vernacular.WsId"] = ByValue,
        ["CustomView.Analysis.WsId"] = ByValue,
        ["ViewAssignment.ViewId"] = "readers ignore a view that is gone, and see it again when it comes back",
        ["Plugin.MediaUri"] = File,
        ["WritingSystem.WsId"] = OwnId,
        ["MorphType.Kind"] = OwnId,
    };

    public static IEnumerable<object[]> ObjectTypes() => LcmCrdtKernel.AllObjectTypes()
        .Except([typeof(RemoteResource<LcmFileMetadata>)]) // Harmony's own type
        .Select(type => new object[] { type });

    [Theory]
    [MemberData(nameof(ObjectTypes))]
    public void EverythingAnObjectPointsAt_IsReportedAndRemoved_OrHasAReason(Type type)
    {
        var pointers = Pointers(type).ToArray();
        pointers.Select(p => p.Path).Should().OnlyHaveUniqueItems();
        var wrong = pointers.Select(p => (p.Path, Problem: ProblemOf(type, p)))
            .Where(p => p.Problem is not null != NotReported.ContainsKey(p.Path))
            .Select(p => $"{p.Path}: {p.Problem ?? $"is reported and removed, so take it out of {nameof(NotReported)}"}");

        wrong.Should().BeEmpty($"a property that points at another object is in GetReferences and RemoveReference, or in {nameof(NotReported)} with a reason");
    }

    [Fact]
    public void ReasonsAreOnlyGivenForWhatExists()
    {
        var paths = ObjectTypes().SelectMany(type => Pointers((Type)type[0])).Select(p => p.Path);

        NotReported.Keys.Except(paths).Should().BeEmpty();
    }

    /// <summary>Deleting the row that a foreign key points at fails, unless Harmony knows about the reference</summary>
    [Fact]
    public void NoForeignKeyIsAnException()
    {
        var types = ObjectTypes().Select(type => (Type)type[0]).ToHashSet();
        var foreignKeys = fixture.DbContext.Model.GetEntityTypes()
            .Where(entity => types.Contains(entity.ClrType))
            .SelectMany(entity => entity.GetForeignKeys())
            .Where(key => types.Contains(key.PrincipalEntityType.ClrType))
            .SelectMany(key => key.Properties, (key, property) => $"{key.DeclaringEntityType.ClrType.Name}.{property.Name}")
            .ToArray();

        foreignKeys.Should().NotBeEmpty();
        foreignKeys.Should().NotIntersectWith(NotReported.Keys);
    }

    /// <summary>
    /// The other order: Harmony removes a reference when the object is deleted, but a change that comes after that, by
    /// someone who didn't know about it yet, has to look for itself.
    /// </summary>
    [Fact]
    public async Task NoChangeRefersToWhatWasDeletedBefore()
    {
        List<string> wrong = [];
        HashSet<Type> deleted = [];
        var count = UseChangesTests.AllChangesInDependencyOrder().Count;
        for (var i = 0; i < count; i++)
        {
            var changes = UseChangesTests.AllChangesInDependencyOrder().ToList();
            var created = changes[i];
            if (!created.SupportsNewEntity() || created.EntityType is not { } type) continue;
            var deleteType = typeof(DeleteChange<>).MakeGenericType(type);
            if (!LcmCrdtKernel.AllChangeTypes().Contains(deleteType)) continue; // nothing can delete it
            deleted.Add(type);
            changes.Insert(i + 1, (IChange)Activator.CreateInstance(deleteType, created.EntityId)!);

            await using var app = MiniLcmApiFixture.Create(seedWs: false);
            await app.InitializeAsync();
            foreach (var change in changes)
            {
                await app.DataModel.AddChange(Guid.NewGuid(), change);
                if (change.EntityId == created.EntityId) continue;
                var snapshot = await app.DataModel.GetLatestSnapshotByObjectId(change.EntityId);
                if (!snapshot.EntityIsDeleted && snapshot.References.Contains(created.EntityId))
                    wrong.Add($"{change.GetType().Name} leaves a reference to a deleted {type.Name}");
            }
        }

        deleted.Should().Contain([typeof(Entry), typeof(Sense), typeof(PartOfSpeech), typeof(Publication)]);
        wrong.Distinct().Should().BeEmpty();
    }

    private static string? ProblemOf(Type type, Pointer pointer)
    {
        if (!pointer.IsById) return "doesn't point by id, so it can't be reported";
        var id = Guid.NewGuid();
        var obj = (IObjectWithId)New(type);
        SetIds(obj);
        pointer.Set(obj, id);
        if (!obj.GetReferences().Contains(id)) return "isn't in GetReferences";
        var time = DateTimeOffset.UtcNow;
        obj.RemoveReference(id, time);
        if (obj.DeletedAt == time) return null;
        if (obj.DeletedAt is not null) return "RemoveReference deletes the object at another time than that of the commit";
        return obj.GetReferences().Contains(id) || Contains(pointer.Get(obj), id) ? "is still there after RemoveReference" : null;
    }

    /// <summary>A property, also of a part, that is of a type or has a name that says it points at another object</summary>
    private record Pointer(string Path, bool IsById, Action<object, Guid> Set, Func<object, object?> Get);

    private static IEnumerable<Pointer> Pointers(Type type, string? path = null)
    {
        foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (property.SetMethod is null || property.GetIndexParameters().Length > 0 || property.Name == "EqualityContract") continue;
            if (path is null && property.Name == nameof(IObjectWithId.Id)) continue;
            var propertyPath = $"{path ?? type.Name}.{property.Name}";
            if (ValueWith(property.PropertyType) is { } valueWith)
            {
                yield return new Pointer(propertyPath, true, (obj, id) =>
                {
                    property.SetValue(obj, valueWith(id));
                    // a copy beside its id, as Sense.PartOfSpeech
                    type.GetProperty(property.Name + "Id")?.SetValue(obj, id);
                }, property.GetValue);
                continue;
            }

            var part = ItemType(property.PropertyType);
            // a kind of collection that this test can't look into counts too, so that nothing hides in it
            var isUnknownCollection = part != typeof(string) && part.IsAssignableTo(typeof(IEnumerable)) && !IsText(part);
            if (isUnknownCollection || PointsByValue(part) || (part == typeof(string) && property.Name.TrimEnd('s').EndsWith("Id")))
            {
                yield return new Pointer(propertyPath, false, (_, _) => { }, _ => null);
                continue;
            }
            if (!IsPart(part)) continue;
            foreach (var inner in Pointers(part, propertyPath))
            {
                yield return inner with
                {
                    Set = (obj, id) =>
                    {
                        var value = New(part);
                        inner.Set(value, id);
                        property.SetValue(obj, part == property.PropertyType ? value : ListOf(property.PropertyType, part, value));
                    },
                    Get = property.GetValue,
                };
            }
        }
    }

    /// <summary>How to make a value of this type that points at an id, or null when it points at nothing by id</summary>
    private static Func<Guid, object>? ValueWith(Type type)
    {
        if (type == typeof(Guid) || type == typeof(Guid?)) return id => id;
        if (type.IsAssignableTo(typeof(IObjectWithId))) return id =>
        {
            var value = New(type);
            type.GetProperty(nameof(IObjectWithId.Id))!.SetValue(value, id);
            return value;
        };
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>) && type.GetGenericArguments()[0] == typeof(Guid)) return id =>
        {
            var value = (IDictionary)Activator.CreateInstance(type)!;
            value[id] = New(type.GetGenericArguments()[1]);
            return value;
        };
        var item = ItemType(type);
        return item == type || ValueWith(item) is not { } itemWith ? null : id => ListOf(type, item, itemWith(id));
    }

    private static bool PointsByValue(Type type) => type == typeof(WritingSystemId) || type == typeof(MorphTypeKind) || type == typeof(MediaUri);

    /// <summary>Texts have writing systems and audio files in them, but those are their content</summary>
    private static bool IsText(Type type) => type == typeof(MultiString) || type == typeof(RichMultiString) || type == typeof(RichString);

    private static bool IsPart(Type type) => type.IsClass && type.Assembly == typeof(Entry).Assembly && !type.IsAssignableTo(typeof(IEnumerable)) && !IsText(type);

    private static Type ItemType(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string)) return type;
        if (type.IsArray) return type.GetElementType()!;
        return type.IsGenericType && type.GetGenericArguments() is [var item] && type.IsAssignableTo(typeof(IEnumerable)) ? item : type;
    }

    private static object ListOf(Type listType, Type itemType, object item)
    {
        var array = Array.CreateInstance(itemType, 1);
        array.SetValue(item, 0);
        return listType.IsArray ? array : Activator.CreateInstance(typeof(List<>).MakeGenericType(itemType), array)!;
    }

    private static object New(Type type)
    {
        if (type.IsArray) return Array.CreateInstance(type.GetElementType()!, 0);
        if (type.GetConstructor(Type.EmptyTypes) is not null) return Activator.CreateInstance(type)!;
        var constructor = type.GetConstructors().MinBy(c => c.GetParameters().Length)!;
        return constructor.Invoke([.. constructor.GetParameters().Select(p => p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType)
            : p.ParameterType.IsArray ? New(p.ParameterType) : null)]);
    }

    /// <summary>Some objects refuse to be read without an id, and none may be deleted because two of its ids are both empty</summary>
    private static void SetIds(IObjectWithId obj)
    {
        foreach (var property in obj.GetType().GetProperties().Where(p => p.PropertyType == typeof(Guid) && p.SetMethod is not null))
        {
            property.SetValue(obj, Guid.NewGuid());
        }
    }

    private static bool Contains(object? value, Guid id) => value switch
    {
        null => false,
        Guid guid => guid == id,
        IObjectWithId obj => obj.Id == id,
        IDictionary dictionary => dictionary.Keys.Cast<object>().Any(key => Contains(key, id)),
        IEnumerable items and not string => items.Cast<object>().Any(item => Contains(item, id)),
        _ => IsPart(value.GetType()) && value.GetType().GetProperties()
            .Any(p => p.GetIndexParameters().Length == 0 && Contains(p.GetValue(value), id)),
    };
}
