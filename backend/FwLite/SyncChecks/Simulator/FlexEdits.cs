using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;

namespace SyncChecks.Simulator;

/// <summary>Edits of the known entries, made with liblcm as FLEx does.</summary>
public static class FlexEdits
{
    extension(LcmCache cache)
    {
        public ILexEntry Entry(int entry) => cache.ServiceLocator.GetInstance<ILexEntryRepository>().GetObject(SimulatedProject.EntryId(entry));

        public ILexSense Sense(int entry, int sense) => cache.ServiceLocator.GetInstance<ILexSenseRepository>().GetObject(SimulatedProject.SenseId(entry, sense));

        public void SetGloss(int entry, int sense, string text, string writingSystem = "en") =>
            cache.Sense(entry, sense).Gloss.set_String(cache.WritingSystem(writingSystem), text);

        public void SetPlainDefinition(int entry, int sense, string text) =>
            cache.Sense(entry, sense).Definition.set_String(cache.WritingSystem("en"), TsStringUtils.MakeString(text, cache.WritingSystem("en")));

        public void SetCitationForm(int entry, string text) => cache.Entry(entry).CitationForm.set_String(cache.WritingSystem("seh"), text);

        public void MoveSense(int entry, int from, int to)
        {
            var senses = cache.Entry(entry).SensesOS;
            // Moving within a list counts the item that is still in its old place
            senses.MoveTo(from, from, senses, to > from ? to + 1 : to);
        }

        public void AddSense(int entry, string gloss)
        {
            var sense = cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create();
            cache.Entry(entry).SensesOS.Add(sense);
            sense.Gloss.SetAnalysisDefaultWritingSystem(gloss);
            sense.Gloss.set_String(cache.WritingSystem("en"), gloss);
        }

        public void AddSense(int entry, string gloss, Guid id)
        {
            var sense = cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(id, cache.Entry(entry));
            sense.Gloss.set_String(cache.WritingSystem("en"), gloss);
        }

        public void AddExample(int entry, int sense, string text, Guid id)
        {
            var example = cache.ServiceLocator.GetInstance<ILexExampleSentenceFactory>().Create(id, cache.Sense(entry, sense));
            example.Example.set_String(cache.WritingSystem("seh"), TsStringUtils.MakeString(text, cache.WritingSystem("seh")));
        }

        public void AddSemanticDomain(int entry, int sense, Guid domain) =>
            cache.Sense(entry, sense).SemanticDomainsRC.Add(cache.ServiceLocator.GetInstance<ICmSemanticDomainRepository>().GetObject(domain));

        /// <summary>The definition the known entries start with, except for what is given.</summary>
        public void SetDefinition(int entry, int sense, string start = "plain ", string end = " end", bool endIsItalic = false)
        {
            var text = TsStringUtils.MakeIncStrBldr();
            Append(start, bold: false, italic: false);
            Append("bold", bold: true, italic: false);
            Append(end, bold: false, italic: endIsItalic);
            cache.Sense(entry, sense).Definition.set_String(cache.WritingSystem("en"), text.GetString());

            void Append(string run, bool bold, bool italic)
            {
                text.SetIntPropValues((int)FwTextPropType.ktptWs, 0, cache.WritingSystem("en"));
                SetToggle(FwTextPropType.ktptBold, bold);
                SetToggle(FwTextPropType.ktptItalic, italic);
                text.Append(run);
            }

            void SetToggle(FwTextPropType property, bool on) => text.SetIntPropValues((int)property,
                on ? (int)FwTextPropVar.ktpvEnum : -1, on ? (int)FwTextToggleVal.kttvForceOn : -1);
        }

        /// <summary>A custom field of entries with one text</summary>
        public void SetCustomField(int entry, string text)
        {
            var field = cache.MetaDataCacheAccessor.GetFieldId("LexEntry", "Singular", true);
            var english = cache.WritingSystem("en");
            cache.DomainDataByFlid.SetString(cache.Entry(entry).Hvo, field, TsStringUtils.MakeString(text, english));
        }

        public void AddPronunciation(int entry, string form)
        {
            var pronunciation = cache.ServiceLocator.GetInstance<ILexPronunciationFactory>().Create();
            cache.Entry(entry).PronunciationsOS.Add(pronunciation);
            pronunciation.Form.SetVernacularDefaultWritingSystem(form);
        }

        private int WritingSystem(string id) => cache.WritingSystemFactory.GetWsFromStr(id);
    }
}
