using FluentValidation;
using MiniLcm.Models;

namespace MiniLcm.Validators;

public class MorphTypeValidator : AbstractValidator<MorphType>
{
    public MorphTypeValidator()
    {
        RuleFor(s => s.Id).Must(BeCanonicalGuid).WithMessage((s) => $"Id {s.Id} is not a canonical morph-type Id. Custom morph types are not supported. ({s.Name} - {s.Kind})");
        RuleFor(m => m.DeletedAt).Null();
        // Not required: FLEx users can clear them
        RuleFor(m => m.Name).NoEmptyValues(m => $"{m.Kind} - {m.Id}");
        RuleFor(m => m.Abbreviation).NoEmptyValues(m => $"{m.Kind} - {m.Id}");
    }

    private bool BeCanonicalGuid(Guid id)
    {
        return CanonicalMorphTypes.IsCanonical(id);
    }
}
