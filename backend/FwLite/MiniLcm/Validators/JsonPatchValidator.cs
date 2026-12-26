using FluentValidation;
using SystemTextJsonPatch;

namespace MiniLcm.Validators;

internal static class JsonPatchValidator
{
    public static IRuleBuilderOptionsConditions<UpdateObjectInput<T>, JsonPatchDocument<T>> DoesNotChangeProperty<T>(
        this IRuleBuilder<UpdateObjectInput<T>, JsonPatchDocument<T>> builder,
        string propertyName//todo handle this better
    ) where T : class
    {
        return builder.Custom((document, context) =>
        {
            if (document.Operations.Any(o =>
                    string.Equals(o.Path,
                        $"/{propertyName}",
                        StringComparison.InvariantCultureIgnoreCase)))
                context.AddFailure(propertyName, "Not allowed to update " + propertyName);
        });
    }

    /// <param name="allowedPaths">A path ending in <c>/*</c> allows everything below it, but not the property itself</param>
    public static IRuleBuilderOptionsConditions<UpdateObjectInput<T>, JsonPatchDocument<T>> OnlyChanges<T>(
        this IRuleBuilder<UpdateObjectInput<T>, JsonPatchDocument<T>> builder,
        params string[] allowedPaths
    ) where T : class
    {
        return builder.Custom((document, context) =>
        {
            // A move also changes the path it takes the value from
            var changed = document.Operations.SelectMany(o => string.IsNullOrEmpty(o.From) ? [o.Path] : new[] { o.Path, o.From });
            foreach (var path in changed.Where(p => !allowedPaths.Any(allowed => Matches(p, allowed))))
                context.AddFailure(path ?? "", "Not allowed to update " + path);
        });

        static bool Matches(string? path, string allowed)
        {
            if (!allowed.EndsWith("/*")) return string.Equals(path, allowed, StringComparison.OrdinalIgnoreCase);
            return path?.Length >= allowed.Length && path.StartsWith(allowed[..^1], StringComparison.OrdinalIgnoreCase);
        }
    }

    public static IRuleBuilderOptionsConditions<UpdateObjectInput<T>, JsonPatchDocument<T>> DoesNotChangePropertyTo<T, V>(
        this IRuleBuilder<UpdateObjectInput<T>, JsonPatchDocument<T>> builder,
        string propertyName,
        V forbiddenValue,
        string message
    ) where T : class
    {
        return builder.Custom((document, context) =>
        {
            if (document.Operations.Any(o =>
                    string.Equals(o.Path, $"/{propertyName}", StringComparison.OrdinalIgnoreCase)
                    && Equals(o.Value, forbiddenValue)))
                context.AddFailure(propertyName, message);
        });
    }
}
