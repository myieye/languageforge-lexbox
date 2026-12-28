using System.Diagnostics.CodeAnalysis;
using MiniLcm.Models;
using SIL.LCModel;

namespace FwDataMiniLcmBridge.Api.UpdateProxy;

/// <summary>Only the flag and the comment can be patched</summary>
public record UpdateVariantProxy : Variant
{
    private readonly ILexEntryRef _lexEntryRef;
    private readonly FwDataMiniLcmApi _lexboxLcmApi;

    [SetsRequiredMembers]
    public UpdateVariantProxy(ILexEntryRef lexEntryRef, FwDataMiniLcmApi lexboxLcmApi)
    {
        _lexEntryRef = lexEntryRef;
        _lexboxLcmApi = lexboxLcmApi;
    }

    public override required Guid VariantEntryId
    {
        get => _lexEntryRef.Owner.Guid;
        set => throw new NotImplementedException();
    }

    public override required Guid MainEntryId
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public override Guid? MainSenseId
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public override List<VariantTypeRef> Types
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public override bool HideMinorEntry
    {
        get => _lexEntryRef.HideMinorEntry != 0;
        // An int in LCM: only written when it flips, so any other value than 1 survives
        set
        {
            if (_lexEntryRef.HideMinorEntry != 0 != value)
                _lexEntryRef.HideMinorEntry = value ? 1 : 0;
        }
    }

    public override RichMultiString Comment
    {
        get => new UpdateRichMultiStringProxy(_lexEntryRef.Summary, _lexboxLcmApi);
        set
        {
        }
    }
}
