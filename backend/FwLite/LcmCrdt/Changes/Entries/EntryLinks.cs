using LcmCrdt.Changes.Dynamic;
using LcmCrdt.Changes.Merging;
using LcmCrdt.Objects;
using LcmCrdt.Utils;
using MiniLcm.Validators;
using SIL.Harmony.Changes;
using SIL.Harmony.Core;

namespace LcmCrdt.Changes.Entries;

/// <summary>The links from an entry to other entries. Components and variants together must not make a loop.</summary>
internal static class EntryLinks
{
    public static LinkGraph.Link ToLink(this ComplexFormComponent c) =>
        new(c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId is not null);

    public static LinkGraph.Link ToLink(this Variant v) =>
        new(v.VariantEntryId, v.MainEntryId, v.MainSenseId is not null);

    /// <summary>Every type that links an entry or sense and copies something of it. One that is missing here keeps old copies</summary>
    internal static readonly string[] LinkTypes =
        [MiniLcmCrdtAdapter.GetObjectTypeName(typeof(ComplexFormComponent)), MiniLcmCrdtAdapter.GetObjectTypeName(typeof(Variant))];

    /// <summary>The components and variants that link the entry or sense, from either end</summary>
    public static IAsyncEnumerable<object> GetLinksReferencing(this IChangeContext context, Guid id) => context.GetObjectsReferencing(id, LinkTypes);

    /// <summary>The linking entry, and the sense or else entry it links</summary>
    public static (Guid From, Guid Target) LinkedIds(this object link) => link switch
    {
        ComplexFormComponent c => (c.ComplexFormEntryId, c.ComponentSenseId ?? c.ComponentEntryId),
        Variant v => v.Ends(),
        _ => throw new NotSupportedException($"{link.GetType().Name} isn't a link")
    };

    public static ValueTask<bool> WouldCreateLoop(this IChangeContext context, LinkGraph.Link candidate)
    {
        return LinkGraph.WouldCreateLoop(candidate, context.LinksFrom, throughSenses: false);
    }

    /// <summary>Whether merging the two would close a loop through others. A direct link between them just goes.</summary>
    public static async ValueTask<bool> AreLinkedThroughOthers(this IChangeContext context, Guid a, Guid b)
    {
        return await IsLinked(a, b) || await IsLinked(b, a);

        ValueTask<bool> IsLinked(Guid from, Guid to) => LinkGraph.WouldCreateLoop(new(to, from, false),
            id => context.LinksFrom(id).Where(l => (l.FromEntryId, l.ToEntryId) != (from, to)), throughSenses: false);
    }

    private static async IAsyncEnumerable<LinkGraph.Link> LinksFrom(this IChangeContext context, Guid entryId)
    {
        await foreach (var o in context.GetLinksReferencing(entryId))
        {
            if (o is ComplexFormComponent { DeletedAt: null } c && c.ComplexFormEntryId == entryId) yield return c.ToLink();
            if (o is Variant { DeletedAt: null } v && v.VariantEntryId == entryId) yield return v.ToLink();
        }
    }

    /// <summary>
    /// After a merge or its undo: links the entries and senses that those of the link were merged into, or drops the link if it would link
    /// an entry to itself or repeat another one. Brings back a deleted link, unless something it links is gone or it isn't allowed any more.
    /// As when a sense moves, a link to a sense stays when that is in the linking entry itself.
    /// </summary>
    public static async ValueTask LinkWhatIsThere(this IChangeContext context, ComplexFormComponent link)
    {
        var from = await context.FollowMerges(link.ComplexFormEntryId, new MovedByMerge(link.Id, link.Order));
        var target = await context.FollowMerges(link.ComponentSenseId ?? link.ComponentEntryId, new MovedByMerge(link.Id, IsTarget: true));
        if (await context.EntryOf(target) is not { } to || await context.IsObjectDeleted(from)) return;
        var sameLink = await context.GetObjectsReferencing<ComplexFormComponent>(from)
            .FirstOrDefaultAsync(c => c.Id != link.Id && c.LinkedIds() == (from, target));
        if (sameLink is not null || !await context.IsAllowed(new(from, to, link.ComponentSenseId is not null), isNew: link.DeletedAt is not null))
        {
            link.DroppedByMerge |= link.DeletedAt is null;
            link.DeletedAt ??= context.Commit.DateTime;
            return;
        }

        link.DeletedAt = null;
        link.DroppedByMerge = false;
        link.ComplexFormEntryId = from;
        if (link.ComponentSenseId is not null)
        {
            link.ComponentSenseId = target;
            if (link.ComponentEntryId != to) link.FollowedSenseFrom ??= link.ComponentEntryId;
        }
        link.ComponentEntryId = to;
        link.ComplexFormHeadword = (await context.GetCurrent<Entry>(from))?.Headword();
        link.ComponentHeadword = (await context.GetCurrent<Entry>(to))?.Headword();
    }

    /// <inheritdoc cref="LinkWhatIsThere(IChangeContext, ComplexFormComponent)"/>
    public static async ValueTask LinkWhatIsThere(this IChangeContext context, Variant link)
    {
        var from = await context.FollowMerges(link.VariantEntryId, new MovedByMerge(link.Id));
        var target = await context.FollowMerges(link.Ends().TargetId, new MovedByMerge(link.Id, IsTarget: true));
        if (await context.EntryOf(target) is not { } to || await context.IsObjectDeleted(from)) return;
        var sameLink = await context.GetObjectsReferencing<Variant>(from)
            .FirstOrDefaultAsync(v => v.Id != link.Id && v.Ends() == (from, target));
        if (sameLink is not null || !await context.IsAllowed(new(from, to, link.MainSenseId is not null), isNew: link.DeletedAt is not null))
        {
            if (sameLink is not null && link.DeletedAt is null) context.Emit(new TakeVariantDetailsChange(sameLink.Id, link.Copy()));
            link.DroppedByMerge |= link.DeletedAt is null;
            link.DeletedAt ??= context.Commit.DateTime;
            return;
        }

        link.DeletedAt = null;
        link.DroppedByMerge = false;
        link.VariantEntryId = from;
        if (link.MainSenseId is not null) link.MainSenseId = target;
        link.MainEntryId = to;
        link.VariantHeadword = (await context.GetCurrent<Entry>(from))?.Headword();
        link.MainHeadword = (await context.GetCurrent<Entry>(to))?.Headword();
    }

    /// <returns>the entry itself or the one the sense is in, null if that is gone</returns>
    private static async ValueTask<Guid?> EntryOf(this IChangeContext context, Guid id) => (await context.GetSnapshot(id))?.Entity.DbObject switch
    {
        Entry { DeletedAt: null } => id,
        Sense { DeletedAt: null } sense => sense.EntryId,
        _ => null
    };

    /// <summary>A merge that would close a loop through others isn't made, so only a link that comes back is checked for that</summary>
    private static async ValueTask<bool> IsAllowed(this IChangeContext context, LinkGraph.Link link, bool isNew) =>
        link.ToSense || (link.FromEntryId != link.ToEntryId && !(isNew && await context.WouldCreateLoop(link)));
}
