using MiniLcm.Filtering;

namespace MiniLcm.Tests;

public class CustomFieldFilterTests
{
    private static readonly CustomFieldDefinition Field = new()
    {
        Id = Guid.Parse("11111111-2222-3333-4444-555555555555"), Class = CustomFieldClass.Sense, Type = CustomFieldType.SingleText, Name = "Remark", Label = "Remark", ValuesAreSynced = true
    };

    private static string Resolve(string filter, CustomFieldDefinition? field = null) => CustomFieldFilter.Resolve(filter, [field ?? Field], _ => "KEY");

    [Theory]
    [InlineData("Senses.CustomFields[11111111-2222-3333-4444-555555555555]=", "Senses.CustomFields[KEY]=")]
    [InlineData("senses.customfields[11111111-2222-3333-4444-555555555555]!=", "senses.customfields[KEY]!=")]
    [InlineData(@"(Note[en]=a|Senses.CustomFields[11111111-2222-3333-4444-555555555555]=), Senses=null", "(Note[en]=a|Senses.CustomFields[KEY]=), Senses=null")]
    // An escaped backslash ends the value, an escaped comma doesn't
    [InlineData(@"Note[en]=a\\,Senses.CustomFields[11111111-2222-3333-4444-555555555555]=", @"Note[en]=a\\,Senses.CustomFields[KEY]=")]
    [InlineData(@"Note[en]=a\,Senses.CustomFields[11111111-2222-3333-4444-555555555555]", @"Note[en]=a\,Senses.CustomFields[11111111-2222-3333-4444-555555555555]")]
    [InlineData("Senses.Gloss[en]=", "Senses.Gloss[en]=")]
    public void Resolve_ReplacesTheIdsInFieldsOnly(string filter, string expected)
    {
        Resolve(filter).Should().Be(expected);
    }

    [Fact]
    public void Resolve_KnowsNothingAboutFieldsWithoutTexts()
    {
        const string filter = "Senses.CustomFields[11111111-2222-3333-4444-555555555555]=";
        Resolve(filter, Field with { ValuesAreSynced = false }).Should().Be("(Senses=null,Senses!=null)");
        Resolve(filter, Field with { Type = "Integer" }).Should().Be("(Senses=null,Senses!=null)");
        Resolve(filter, Field with { Class = CustomFieldClass.Entry }).Should().Be("(Senses=null,Senses!=null)");
        Resolve(filter, Field with { Id = Guid.NewGuid() }).Should().Be("(Senses=null,Senses!=null)");
    }
}
