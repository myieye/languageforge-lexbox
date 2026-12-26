using FluentValidation;
using MiniLcm.Models;

namespace MiniLcm.Validators;

/// <summary>
/// Types are added, removed and moved with their own methods, so that concurrent edits merge.
/// A link to another entry is a new link.
/// </summary>
public class VariantUpdateValidator : AbstractValidator<UpdateObjectInput<Variant>>
{
    public VariantUpdateValidator()
    {
        RuleFor(u => u.Patch).OnlyChanges($"/{nameof(Variant.HideMinorEntry)}", $"/{nameof(Variant.Comment)}/*");
        RuleFor(u => u.Patch.Operations).NotEmpty();
    }
}
