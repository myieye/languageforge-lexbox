using FluentAssertions.Equivalency;
using FluentAssertions.Extensibility;
using MiniLcm.Tests;

[assembly: AssertionEngineInitializer(typeof(FluentAssertGlobalConfig), nameof(FluentAssertGlobalConfig.Initialize))]

namespace MiniLcm.Tests;

public static class FluentAssertGlobalConfig
{
    public static void Initialize()
    {
        AssertionConfiguration.Current.Equivalency.Modify(options => options
            //by default, assertion will use the overriden equality function
            //however that will result in very poor error messages, so we override it
            .ComparingByMembers<RichString>()
            .ComparingByMembers<RichSpan>()
            .Using(new NoCustomFieldValuesStep())
            .Excluding(m => (m.DeclaringType == typeof(ComplexFormComponent) || m.DeclaringType == typeof(Variant) || m.DeclaringType == typeof(WritingSystem))
                            && (m.Name == nameof(ComplexFormComponent.Id) || m.Name == nameof(ComplexFormComponent.MaybeId)))
            );
    }

    /// <summary>
    /// An object made without custom fields is read back with an empty map from CRDT projects and with null from FwData.
    /// Tests of the difference have to check for null themselves.
    /// </summary>
    private class NoCustomFieldValuesStep : IEquivalencyStep
    {
        public EquivalencyResult Handle(Comparands comparands, IEquivalencyValidationContext context, IValidateChildNodeEquivalency valueChildNodes)
        {
            return comparands.CompileTimeType == typeof(CustomFieldValues)
                && comparands.Subject is null or CustomFieldValues { Texts.Count: 0 }
                && comparands.Expectation is null or CustomFieldValues { Texts.Count: 0 }
                ? EquivalencyResult.EquivalencyProven
                : EquivalencyResult.ContinueWithNext;
        }
    }
}
