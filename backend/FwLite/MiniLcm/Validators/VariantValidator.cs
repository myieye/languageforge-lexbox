using FluentValidation;
using MiniLcm.Models;

namespace MiniLcm.Validators;

internal class VariantValidator : AbstractValidator<Variant>
{
    public VariantValidator()
    {
        RuleFor(v => v.DeletedAt).Null();
        // In an entry one of them may be left out, because it can only be that entry
        RuleFor(v => v.MainEntryId).NotEqual(v => v.VariantEntryId)
            .When(v => v.VariantEntryId != Guid.Empty)
            .WithMessage(v => $"Variant {GetIdentifier(v)} must not be a variant of itself.");
        RuleFor(v => v.Comment).NoEmptyValues(GetIdentifier).NoDefaultWritingSystems(GetIdentifier);
        RuleForEach(v => v.Types).Must(t => t.Id != Guid.Empty)
            .WithMessage(v => $"Variant {GetIdentifier(v)} has a type without an id.");
    }

    private static string GetIdentifier(Variant variant)
    {
        return $"{variant.VariantEntryId} -> {variant.MainSenseId ?? variant.MainEntryId}";
    }
}
