using FluentValidation.TestHelper;
using MiniLcm.Validators;

namespace MiniLcm.Tests.Validators;

public class SemanticDomainValidatorTests
{
    private readonly SemanticDomainValidator _validator = new();

    [Fact]
    public void Succeeds_WithoutNameAndCode()
    {
        _validator.TestValidate(new SemanticDomain { Id = Guid.NewGuid() }).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Fails_WhenNameHasAnEmptyValue()
    {
        _validator.TestValidate(new SemanticDomain { Id = Guid.NewGuid(), Name = { { "en", "" } } })
            .ShouldHaveValidationErrorFor(s => s.Name);
    }

    [Fact]
    public void Fails_WhenPredefinedIdIsUnknown()
    {
        _validator.TestValidate(new SemanticDomain { Id = Guid.NewGuid(), Predefined = true })
            .ShouldHaveValidationErrorFor(s => s.Id);
    }
}
