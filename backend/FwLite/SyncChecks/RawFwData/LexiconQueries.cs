using System.Xml.Linq;

namespace SyncChecks.RawFwData;

/// <summary>Finds objects for a scenario to work on. Always the same ones, because everything is ordered by id.</summary>
public static class LexiconQueries
{
    extension(RawProject project)
    {
        public IEnumerable<RawObject> All(string className) => project.Objects.Values.Where(o => o.Class == className).OrderBy(o => o.Id, StringComparer.Ordinal);

        public RawObject LangProject => project.Objects.Values.Single(o => o.Class == "LangProject");

        /// <summary>Current vernacular writing systems, the default first</summary>
        public string[] Vernacular => project.LangProject.Value("CurVernWss").Split(' ');

        /// <summary>Current analysis writing systems, the default first</summary>
        public string[] Analysis => project.LangProject.Value("CurAnalysisWss").Split(' ');

        /// <summary>The main dictionary, the only publication that a new entry is in</summary>
        public string MainPublication => project.Publications[0];

        public string AllButTheMainPublication => string.Join(' ', project.Publications[1..].Order(StringComparer.Ordinal));

        private string[] Publications =>
            project.Objects[project.Objects.Values.Single(o => o.Class == "LexDb").References("PublicationTypes")[0]].References("Possibilities");

        /// <summary>The entry with this form in the default vernacular writing system</summary>
        public RawObject Entry(string form)
        {
            var ws = project.Vernacular[0];
            return project.All("LexEntry").First(e => project.Owned(e, "LexemeForm") is [var lexemeForm] && lexemeForm.Text("Form", ws) == form);
        }

        public RawObject[] Owned(RawObject owner, string property) => [.. owner.OwnedObjects.GetValueOrDefault(property, []).Select(id => project.Objects[id])];

        /// <summary>The object and everything in it, at any depth</summary>
        public IEnumerable<RawObject> WithOwned(RawObject obj) =>
            obj.OwnedObjects.Values.SelectMany(ids => ids).SelectMany(id => project.WithOwned(project.Objects[id])).Prepend(obj);

        public RawObject[] Senses(RawObject entryOrSense) => project.Owned(entryOrSense, "Senses");

        /// <summary>The object that a property refers to, if it has one</summary>
        public RawObject? Reference(RawObject obj, string property) =>
            obj.References(property) is [var id, ..] ? project.Objects.GetValueOrDefault(id) : null;

        /// <summary>
        /// Stems with a form and a sense, no homographs, no links to or from other entries and no custom fields.
        /// An edit of an entry like this can only concern the entry itself, and liblcm doesn't rewrite anything else in it.
        /// </summary>
        public RawObject[] PlainEntries()
        {
            var linked = project.All("LexEntryRef").Concat(project.All(RawObject.VariantClass)).SelectMany(r => r.References("ComponentLexemes")).ToHashSet();
            var ws = project.Vernacular[0];
            const string stem = "d7f713e8-e8cf-11d3-9764-00c04f186933";
            return
            [
                .. project.All("LexEntry").Where(e =>
                    e.Value("HomographNumber") == "0" && !e.OwnedObjects.ContainsKey("EntryRefs")
                    && project.Owned(e, "LexemeForm") is [{ Class: "MoStemAllomorph" } form]
                    && form.Text("Form", ws) != "" && form.References("MorphType") is [var type] && type == stem
                    && project.Senses(e).Length > 0 && !project.WithOwned(e).Any(o => linked.Contains(o.Id) || o.HasCustomFields)),
            ];
        }
    }

    extension(RawObject obj)
    {
        public Guid Guid => Guid.Parse(obj.Id);

        public string Value(string property) => obj.Part(property) is { } value ? value.Attribute("val")?.Value ?? value.Value : "";

        public string Text(string property, string writingSystem) => obj.Parts.GetValueOrDefault(new(property, writingSystem))?.Value ?? "";

        public string[] References(string property) => [.. obj.Part(property)?.Elements("objsur").Select(o => o.Attribute("guid")!.Value) ?? []];

        public bool Has(string property) => obj.Parts.Keys.Any(p => p.Property == property);

        public bool HasCustomFields => obj.Parts.Keys.Any(p => p.Property.StartsWith(PropertyPart.CustomFieldPrefix));

        private XElement? Part(string property) => obj.Parts.GetValueOrDefault(new(property));
    }
}
