using FluentValidation;
using MiniLcm.Models;

namespace MiniLcm.Validators;

internal class ComplexFormTypeValidator : AbstractValidator<ComplexFormType>
{
    public ComplexFormTypeValidator()
    {
        RuleFor(c => c.DeletedAt).Null();
        // Not required: FLEx projects have types without a name
        RuleFor(c => c.Name).NoEmptyValues(c => c.Id.ToString("D"));
    }
}
