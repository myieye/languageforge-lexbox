namespace MiniLcm.Models;

/// <summary>
/// The variant types of every new FieldWorks project, copied from:
/// https://github.com/sillsdev/liblcm/blob/master/src/SIL.LCModel/Templates/NewLangProj.fwdata
/// </summary>
public static class CanonicalVariantTypes
{
    public static readonly IReadOnlyList<VariantType> All =
    [
        Create("3942addb-99fd-43e9-ab7d-99025ceb0d4e", "Unspecified Variant"),
        Create("024b62c9-93b3-41a0-ab19-587a0030219a", "Dialectal Variant"),
        Create("4343b1ef-b54f-4fa4-9998-271319a6d74c", "Free Variant"),
        Create("01d4fbc1-3b0c-4f52-9163-7ab0d4f4711c", "Irregularly Inflected Form"),
        Create("a32f1d1c-4832-46a2-9732-c2276d6547e8", "Plural"),
        Create("837ebe72-8c1d-4864-95d9-fa313c499d78", "Past"),
        Create("0c4663b3-4d9a-47af-b9a1-c8565d8112ed", "Spelling Variant"),
    ];

    private static VariantType Create(string id, string name) => new() { Id = new Guid(id), Name = new() { { "en", name } } };
}
