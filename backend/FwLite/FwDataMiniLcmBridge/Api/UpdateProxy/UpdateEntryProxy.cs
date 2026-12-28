using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;

namespace FwDataMiniLcmBridge.Api.UpdateProxy;

public record UpdateEntryProxy : Entry
{
    private readonly ILexEntry _lcmEntry;
    private readonly FwDataMiniLcmApi _lexboxLcmApi;

    public UpdateEntryProxy(ILexEntry lcmEntry, FwDataMiniLcmApi lexboxLcmApi)
    {
        _lcmEntry = lcmEntry;
        Id = lcmEntry.Guid;
        _lexboxLcmApi = lexboxLcmApi;
    }

    public override CustomFieldValues? CustomFields
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public override MultiString LexemeForm
    {
        get
        {
            var form = _lcmEntry.LexemeFormOA ?? CreateLexemeForm();
            return new UpdateMultiStringProxy(form.Form, _lexboxLcmApi);
        }
        set => throw new NotImplementedException();
    }

    /// <summary>FLEx also gives the first form of an entry a type. It leaves forms without one out when it analyzes texts.</summary>
    private IMoForm CreateLexemeForm()
    {
        var morphType = LcmHelpers.FromLcmMorphType(_lcmEntry.PrimaryMorphType);
        return LcmHelpers.SetLexemeForm(_lcmEntry, morphType == MorphTypeKind.Unknown ? MorphTypeKind.Stem : morphType, _lexboxLcmApi.Cache);
    }

    public override MultiString CitationForm
    {
        get => new UpdateMultiStringProxy(_lcmEntry.CitationForm, _lexboxLcmApi);
        set => throw new NotImplementedException();
    }

    public override RichMultiString LiteralMeaning
    {
        get => new UpdateRichMultiStringProxy(_lcmEntry.LiteralMeaning, _lexboxLcmApi);
        set => throw new NotImplementedException();
    }

    public override MorphTypeKind MorphType
    {
        get => throw new NotImplementedException();
        set => _lexboxLcmApi.SetMorphType(_lcmEntry, value);
    }

    public override List<Sense> Senses
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public override List<ComplexFormComponent> Components
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public override List<ComplexFormComponent> ComplexForms
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public override List<ComplexFormType> ComplexFormTypes
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public override List<Publication> PublishIn
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public override RichMultiString Note
    {
        get => new UpdateRichMultiStringProxy(_lcmEntry.Comment, _lexboxLcmApi);
        set => throw new NotImplementedException();
    }

    public override int HomographNumber
    {
        get => _lcmEntry.HomographNumber;
        set
        {
            _lcmEntry.HomographNumber = value;
            _lexboxLcmApi.EntriesRepository.CorrectHomographNumbers(_lcmEntry);
        }
    }
}

public class UpdateMultiStringProxy(ITsMultiString multiString, FwDataMiniLcmApi lexboxLcmApi) : MultiString
{
    public override IDictionary<WritingSystemId, string> Values { get; } =
        new UpdateDictionaryProxy(multiString, lexboxLcmApi);

    public override MultiString Copy()
    {
        return new UpdateMultiStringProxy(multiString, lexboxLcmApi);
    }
}


public class UpdateRichMultiStringProxy(ITsMultiString multiString, FwDataMiniLcmApi lexboxLcmApi) : RichMultiString(new
    UpdateRichMultiStringDictionaryProxy(multiString, lexboxLcmApi))
{
}
