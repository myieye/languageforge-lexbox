using LcmCrdt.Changes.Dynamic;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Utils;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony.Config;
using SIL.Harmony.Core;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// The lookups that name the types have to find what going through everything finds, or a copy stays out of date, and only on the devices
/// that asked at that moment. This asks both ways after every change to an object, in every replay, with whatever is stored by then
/// and what isn't yet. It emits nothing, so the history stays the same.
/// </summary>
internal sealed class LookupControl
{
    /// <summary>These are in an entry or sense and copy nothing from it</summary>
    public static readonly Type[] Contents = [typeof(Sense), typeof(ExampleSentence)];

    /// <summary>How many of the comparisons were about something that is there</summary>
    public int Links, DeletedLinks, OtherReferences, Homographs;

    public void Register(IServiceCollection services) => services.Configure<HarmonyConfig>(config => config.Reactions
        .On<Entry>("control-entry", order: 1000, async (_, after, context) =>
        {
            await CompareLinks(after.Id, context);
            foreach (var key in HomographGroup.LookupKeys(after))
            {
                var found = await context.GetObjectsWithKey<Entry>(key).ToArrayAsync();
                Same(found, await context.GetObjectsWithKey(key).OfType<Entry>().ToArrayAsync());
                Homographs += found.Length > 1 ? 1 : 0;
            }
        })
        .On<Sense>("control-sense", order: 1000, async (_, after, context) =>
        {
            await CompareLinks(after.Id, context);
            await CompareLinks(after.EntryId, context);
        })
        .On<ComplexFormComponent>("control-component", order: 1000, async (_, after, context) => await CompareLinks(after.ComplexFormEntryId, context))
        .On<Variant>("control-variant", order: 1000, async (_, after, context) => await CompareLinks(after.VariantEntryId, context)));

    private async Task CompareLinks(Guid id, IChangeContext context)
    {
        // The faster ones first, so that they can't live on what the control has loaded
        var links = await context.GetLinksReferencing(id).ToArrayAsync();
        var components = await context.GetObjectsReferencing<ComplexFormComponent>(id).ToArrayAsync();
        var variants = await context.GetObjectsReferencing<Variant>(id).ToArrayAsync();
        var withDeleted = await context.GetObjectsReferencing(id, EntryLinks.LinkTypes, includeDeleted: true).ToArrayAsync();

        var all = await context.GetObjectsReferencing(id).ToArrayAsync();
        var allWithDeleted = await context.GetObjectsReferencing(id, includeDeleted: true).ToArrayAsync();
        Same(links, all.Where(IsLink));
        Same(components, all.OfType<ComplexFormComponent>());
        Same(variants, all.OfType<Variant>());
        Same(withDeleted, allWithDeleted.Where(IsLink));
        Links += links.Length;
        DeletedLinks += withDeleted.Length - links.Length;
        OtherReferences += all.Length - links.Length;

        static bool IsLink(object o) => !Contents.Contains(o.GetType());
    }

    /// <summary>In the same order too, because the changes that are emitted follow it</summary>
    private static void Same(IEnumerable<object> found, IEnumerable<object> expected) =>
        found.Cast<IObjectWithId>().Select(o => (o.GetType(), o.Id, o.DeletedAt)).Should()
            .Equal(expected.Cast<IObjectWithId>().Select(o => (o.GetType(), o.Id, o.DeletedAt)));

    public void ShouldHaveComparedLinks()
    {
        Links.Should().BePositive();
        DeletedLinks.Should().BePositive();
        OtherReferences.Should().BePositive();
    }
}
