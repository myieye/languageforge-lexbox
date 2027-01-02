using FluentValidation;
using MiniLcm.Models;

namespace MiniLcm.Validators;

public class SemanticDomainValidator : AbstractValidator<SemanticDomain>
{
    public SemanticDomainValidator()
    {
        RuleFor(s => s.DeletedAt).Null();
        RuleFor(s => s.Id).Must(BeCanonicalGuid).When(s => s.Predefined);
        // Name and code aren't required: FLEx projects have domains without them
        RuleFor(s => s.Name).NoEmptyValues(s => s.Id.ToString("D"));
    }

    private bool BeCanonicalGuid(Guid id)
    {
        return CanonicalGuidsSemanticDomain.CanonicalSemDomGuids.Contains(id);
    }
}
