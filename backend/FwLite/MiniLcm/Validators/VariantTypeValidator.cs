using FluentValidation;
using MiniLcm.Models;

namespace MiniLcm.Validators;

internal class VariantTypeValidator : AbstractValidator<VariantType>
{
    public VariantTypeValidator()
    {
        RuleFor(t => t.DeletedAt).Null();
        // Not required: a type without a name in FieldWorks must not stop the sync
        RuleFor(t => t.Name).NoEmptyValues(t => t.Id.ToString("D"));
    }
}
