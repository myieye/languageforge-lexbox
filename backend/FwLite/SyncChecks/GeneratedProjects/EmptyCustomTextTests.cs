using System.Xml.Linq;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;
using SyncChecks.Projects;

namespace SyncChecks.GeneratedProjects;

/// <summary>
/// What liblcm does by itself, without any code of FwLite. That is why FwDataMiniLcmApi looks for a custom text in liblcm's dictionary before it reads one.
/// When this changes, that isn't needed any more.
/// </summary>
public class EmptyCustomTextTests
{
    /// <param name="read">As FLEx does to show an entry</param>
    [Theory, InlineData(false), InlineData(true)]
    public async Task ReadingACustomFieldWithoutTexts_AddsAnEmptyElement_AndEveryTextStays(bool read)
    {
        await using var workspace = new Workspace();
        var id = Guid.Empty;
        (string Name, CellarPropertyType Type)[] fields =
        [
            ("UnsetText", CellarPropertyType.String), ("UnsetTexts", CellarPropertyType.MultiUnicode), ("UnsetStyled", CellarPropertyType.MultiString),
            ("Text", CellarPropertyType.String), ("Texts", CellarPropertyType.MultiUnicode), ("Styled", CellarPropertyType.MultiString),
        ];
        var flex = await workspace.AddGeneratedProject("empty-custom", ["en", "fr"], ["qaa"], cache =>
        {
            NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
            {
                var model = (IFwMetaDataCacheManaged)cache.MetaDataCacheAccessor;
                foreach (var (name, type) in fields)
                    model.AddCustomField("LexEntry", name, type, 0, "", type == CellarPropertyType.String ? WritingSystemServices.kwsAnal : WritingSystemServices.kwsAnals, Guid.Empty);
                id = cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create().Guid;
            });
            cache.ActionHandlerAccessor.Commit();
        });
        // One writing system or run without text beside others with some
        string[] texts =
        [
            """<Custom name="Styled"><AStr ws="fr"><Run ws="fr">a</Run><Run bold="on" ws="en"> b</Run></AStr></Custom>""",
            """<Custom name="Text"><AStr ws="en"><Run ws="en">c</Run><Run italic="on" ws="fr">d</Run></AStr></Custom>""",
            """<Custom name="Texts"><AUni ws="fr">e</AUni></Custom>""",
        ];
        var before = XDocument.Load(flex.Project.FilePath);
        before.Descendants("CustomField").Should().HaveCount(fields.Length, "liblcm leaves out the texts of a field it doesn't know");
        Entry(before).AddFirst(new[]
        {
            texts[0].Replace("<AStr ws=\"fr\">", "<AStr ws=\"en\"><Run ws=\"en\"></Run></AStr><AStr ws=\"fr\">"),
            texts[1],
            texts[2].Replace("<AUni ws=\"fr\">", "<AUni ws=\"en\"></AUni><AUni ws=\"fr\">"),
        }.Select(xml => XElement.Parse(xml, LoadOptions.PreserveWhitespace)));
        before.Save(flex.Project.FilePath);

        using (var cache = workspace.OpenCache(flex))
        {
            var entry = cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(id);
            var model = (IFwMetaDataCacheManaged)cache.MetaDataCacheAccessor;
            foreach (var (name, type) in read ? fields : [])
            {
                var field = model.GetFieldId2(LexEntryTags.kClassId, name, false);
                if (type == CellarPropertyType.String) cache.DomainDataByFlid.get_StringProp(entry.Hvo, field);
                else cache.DomainDataByFlid.get_MultiStringProp(entry.Hvo, field);
            }
            NonUndoableUnitOfWorkHelper.Do(cache.ActionHandlerAccessor, () =>
                entry.CitationForm.set_String(cache.DefaultVernWs, TsStringUtils.MakeString("edited", cache.DefaultVernWs)));
            cache.ActionHandlerAccessor.Commit();
        }

        var after = Entry(XDocument.Load(flex.Project.FilePath));
        after.Element("CitationForm")!.Value.Trim().Should().Be("edited");
        string[] empty = read ? ["""<Custom name="UnsetStyled" />""", """<Custom name="UnsetTexts" />"""] : [];
        after.Elements("Custom").Select(e => e.ToString(SaveOptions.DisableFormatting)).Should().Equal([.. texts, .. empty]);

        XElement Entry(XDocument file) => file.Descendants("rt").Single(e => (string?)e.Attribute("guid") == $"{id}");
    }
}
