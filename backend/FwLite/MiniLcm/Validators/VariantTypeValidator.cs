using FluentValidation;
using MiniLcm.Models;

namespace MiniLcm.Validators;

internal class VariantTypeValidator : AbstractValidator<VariantType>
{
    public VariantTypeValidator()
    {
        RuleFor(t => t.DeletedAt).Null();
        RuleFor(t => t.Name).Required(t => t.Id.ToString("D")).NoEmptyValues(t => t.Id.ToString("D"));
    }
}
