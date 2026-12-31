using LcmCrdt.Data;
using LcmCrdt;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models.Lcm;
using SIL.Harmony.Db;

namespace DoorOpen;

/// <summary>
/// What links and references of a word say together. The links are what every app writes, so where both could say something they win:
/// 1. A component of a reference counts while a link with the same ends is there. One that never had a link counts too
///    (a loop from FieldWorks): only a link that somebody deleted, or that was refused, takes it out.
/// 2. A link that no reference names goes where today's sync puts it: a component into the word's first reference for complex forms, a variant link
///    into a reference of its own. References are ordered by place, then id.
/// 3. The order of the components of a complex form is that of the links. What has no link keeps its place,
///    and so does a component that is there again.
/// 4. Type, comment and "hide" of a variant are those of its links. A link that differs from the first one of its reference gets one of its own.
/// 5. "Show under", "listed in", and the comment of a complex form are only in the reference, without what doesn't count.
/// Nothing of this is stored.
/// </summary>
public static class WorkedOutReferences
{
    public static async Task<string[]> Of(DeviceApp app, Guid entryId, Func<Guid, string> name)
    {
        await using var db = await app.Services.GetRequiredService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var deleted = (await db.Set<ObjectSnapshot>().AsNoTracking().Where(s => s.EntityIsDeleted).ToArrayAsync()).Select(s => s.Entity.DbObject).ToArray();
        // Also of links that came back: those are found below before anybody looks here
        var components = await db.ComplexFormComponents.ToArrayAsync();
        var variants = await db.Variants.ToArrayAsync();
        var references = (await db.Set<EntryReference>().AsNoTracking().ToArrayAsync());

        async Task<Guid> Follow(Guid id)
        {
            while (await app.DataModel.GetLatest<IObjectWithId>(id) is Entry { DeletedAt: not null, Merged: { } merged }) id = merged.IntoId;
            return id;
        }

        var own = new List<(EntryReference Reference, List<LcmReference> Components)>();
        foreach (var reference in references)
        {
            if (await Follow(reference.OwnerId!.Value) != entryId) continue;
            var items = new List<LcmReference>();
            foreach (var item in (reference.Details.Components ?? []).OrderBy(i => i.Order).ThenBy(i => i.Target).ThenBy(i => i.Occurrence))
                items.Add(item with { Target = await Follow(item.Target) });
            own.Add((reference, items));
        }
        own = [.. own.OrderBy(r => r.Reference.OwnerOrder).ThenBy(r => r.Reference.Id)];

        var links = components.Where(c => c.ComplexFormEntryId == entryId).OrderBy(c => c.Order).ThenBy(c => c.Id).Select(c => c.ComponentSenseId ?? c.ComponentEntryId).Distinct().ToList();
        var variantLinks = variants.Where(v => v.VariantEntryId == entryId).DistinctBy(v => v.Ends()).ToDictionary(v => v.Ends().TargetId);
        var gone = deleted.OfType<ComplexFormComponent>().Where(c => c.ComplexFormEntryId == entryId).Select(c => c.ComponentSenseId ?? c.ComponentEntryId).ToHashSet();
        var goneVariants = deleted.OfType<Variant>().Where(c => c.VariantEntryId == entryId).Select(v => v.Ends().TargetId).ToHashSet();

        var answer = new List<string>();
        var complexForms = own.Where(r => r.Reference.Details.RefType == 1)
            .Select(r => (r.Reference, Items: r.Components.Select(c => c.Target).Where(t => links.Contains(t) || !gone.Contains(t)).ToList())).ToList();
        var unnamed = links.Where(l => complexForms.All(r => !r.Items.Contains(l))).ToArray();
        if (complexForms.Count == 0 && unnamed.Length > 0) answer.Add($"complex form (not stored): {Names(unnamed)}");
        foreach (var (reference, items) in complexForms)
        {
            if (reference == complexForms[0].Reference) items.AddRange(unnamed);
            var linked = new Queue<Guid>(items.Where(links.Contains).Distinct().OrderBy(links.IndexOf));
            var inOrder = items.Select((item, i) => links.Contains(item) && items.IndexOf(item) == i ? linked.Dequeue() : item).ToArray();
            var primary = (reference.Details.PrimaryComponents ?? []).OrderBy(i => i.Order).Select(i => i.Target).Where(items.Contains);
            answer.Add($"complex form {name(reference.Id)}: {Names(inOrder)}; under {Names(primary)}");
        }

        foreach (var (reference, all) in own.Where(r => r.Reference.Details.RefType == 0))
        {
            var items = all.Select(c => c.Target).Where(t => variantLinks.ContainsKey(t) || !goneVariants.Contains(t)).ToArray();
            var first = items.Select(variantLinks.GetValueOrDefault).FirstOrDefault(v => v is not null);
            answer.Add($"variant {name(reference.Id)}: {Names(items.Where(i => !variantLinks.TryGetValue(i, out var v) || Same(v, first!)))}; {Comment(first)}");
            foreach (var item in items)
            {
                if (variantLinks.Remove(item, out var v) && !Same(v, first!)) answer.Add($"variant (not stored): {Names([item])}; {Comment(v)}");
            }
        }
        foreach (var (target, link) in variantLinks.OrderBy(v => name(v.Key))) answer.Add($"variant (not stored): {Names([target])}; {Comment(link)}");
        return [.. answer];

        string Names(IEnumerable<Guid> ids) => string.Join("+", ids.Select(name));
    }

    private static string Comment(Variant? link) => link is null ? "" : string.Join(",", link.Comment.Values.Select(t => t.GetPlainText()));

    private static bool Same(Variant a, Variant b) => a.HideMinorEntry == b.HideMinorEntry && a.Comment.SequenceEqual(b.Comment)
        && a.Types.Select(t => t.Id).ToHashSet().SetEquals(b.Types.Select(t => t.Id));
}
