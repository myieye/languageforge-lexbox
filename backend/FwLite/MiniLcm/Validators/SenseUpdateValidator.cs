using FluentValidation;
using MiniLcm.Models;

namespace MiniLcm.Validators;

public class SenseUpdateValidator : AbstractValidator<UpdateObjectInput<Sense>>
{
    public SenseUpdateValidator()
    {
        RuleFor(u => u.Patch).DoesNotChangeProperty(nameof(Sense.ParentSenseId));
    }
}
