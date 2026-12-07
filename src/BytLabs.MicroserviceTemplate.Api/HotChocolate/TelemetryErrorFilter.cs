using BytLabs.Application.CQS.Queries;
using BytLabs.MicroserviceTemplate.Application.Telemetry;
using HotChocolate;
using HotChocolate.Execution;

namespace BytLabs.MicroserviceTemplate.Api.HotChocolate;

/// <summary>
/// Gives telemetry failures that are not mutation-convention errors a stable GraphQL error code:
/// <see cref="TelemetryNotConfiguredException"/> → <c>TELEMETRY_NOT_CONFIGURED</c>; a query validation
/// failure (e.g. <c>from</c> after <c>to</c>, <c>first</c> &gt; 5000) → <c>VALIDATION_ERROR</c> with the
/// failing fields under <c>extensions.fields</c>. (Mutations report validation as the <c>ValidationError</c>
/// payload error instead.)
/// </summary>
public sealed class TelemetryErrorFilter : IErrorFilter
{
    public const string ValidationErrorCode = "VALIDATION_ERROR";

    public IError OnError(IError error) => error.Exception switch
    {
        TelemetryNotConfiguredException ex => error
            .WithMessage(ex.Message)
            .WithCode(TelemetryNotConfiguredException.Code),
        QueryValidationException ex => error
            .WithMessage(ex.Message)
            .WithCode(ValidationErrorCode)
            .SetExtension("fields", ex.Errors
                .Select(e => new Dictionary<string, object?>
                {
                    ["field"] = e.PropertyName,
                    ["code"] = e.ErrorCode,
                    ["message"] = e.ErrorMessage,
                })
                .ToList()),
        _ => error,
    };
}
