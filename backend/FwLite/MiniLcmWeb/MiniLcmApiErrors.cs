using FluentValidation;
using Gridify;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Exceptions;
using MiniLcm.Models;

namespace MiniLcmWeb;

/// <summary>Turns the exceptions a bad request causes into 4xx problems, for every host of the MiniLcm routes.</summary>
public static class MiniLcmApiErrors
{
    /// <returns>Null when the exception isn't known to be the caller's mistake.</returns>
    public static int? StatusCodeFor(Exception exception) => exception switch
    {
        ValidationException => StatusCodes.Status400BadRequest,
        GridifyMapperException or GridifyFilteringException or GridifyQueryException => StatusCodes.Status400BadRequest,
        InvalidWritingSystemIdException => StatusCodes.Status400BadRequest,
        // The url names a project, entry or sense; a writing system is part of the query or body
        NotFoundException { Type: nameof(WritingSystem) } => StatusCodes.Status400BadRequest,
        NotFoundException => StatusCodes.Status404NotFound,
        DuplicateObjectException => StatusCodes.Status409Conflict,
        _ => null
    };

    /// <summary>Tells the caller what was wrong. Other errors stay without a detail.</summary>
    public static IServiceCollection AddMiniLcmProblemDetails(this IServiceCollection services)
    {
        return services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            if (context.Exception is { } exception && StatusCodeFor(exception) is not null)
                context.ProblemDetails.Detail ??= exception.Message;
        });
    }
}
