using System.Linq.Expressions;
using MiniLcm.Filtering;
using SIL.LCModel;

namespace FwDataMiniLcmBridge;

/// <summary>An entry with one of its senses, or with none if it has none.</summary>
internal record LexSenseRow(ILexEntry Entry, ILexSense? Sense)
{
    public List<ILexSense> Senses => Sense is null ? [] : [Sense];
}

internal class LexSenseRowFilterMapProvider() : SenseRowFilterMapProvider<ILexEntry, LexSenseRow>(
    new LexEntryFilterMapProvider(),
    row => row.Entry,
    nameof(ILexEntry.AllSenses),
    (Expression<Func<LexSenseRow, List<ILexSense>>>)(row => row.Senses));
