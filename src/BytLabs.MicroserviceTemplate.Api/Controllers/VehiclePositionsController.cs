using BytLabs.Application.CQS.Commands;
using BytLabs.Application.CQS.Queries;
using BytLabs.Application.DataAccess.TimeSeries;
using BytLabs.Domain.Exceptions;
using BytLabs.MicroserviceTemplate.Application.Telemetry;
using BytLabs.MicroserviceTemplate.Application.Telemetry.Commands.RecordVehiclePositions;
using BytLabs.MicroserviceTemplate.Application.Telemetry.Dtos;
using BytLabs.MicroserviceTemplate.Application.Telemetry.Queries;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BytLabs.MicroserviceTemplate.Api.Controllers;

/// <summary>Request body of <c>POST /api/vehicles/{vehicleId}/positions</c>.</summary>
public record RecordVehiclePositionsRequest(IReadOnlyList<PositionInput> Positions);

/// <summary>
/// Vehicle-position telemetry over plain REST (not OData: a time series has no <c>$filter</c>
/// semantics - every read is one vehicle and a bounded window, paged with a continuation token).
/// </summary>
[ApiController]
[Route("api/vehicles/{vehicleId:guid}/positions")]
[TelemetryExceptionFilter]
public class VehiclePositionsController : ControllerBase
{
    private readonly IMediator _mediator;

    public VehiclePositionsController(IMediator mediator) => _mediator = mediator;

    /// <summary>Appends positions (1..1000) to the vehicle's series; re-sending a reading overwrites it.</summary>
    [HttpPost]
    public Task<RecordVehiclePositionsResult> Record(
        [FromRoute] Guid vehicleId, [FromBody] RecordVehiclePositionsRequest body, CancellationToken ct)
        => _mediator.Send(new RecordVehiclePositionsCommand(vehicleId, body.Positions ?? []), ct);

    /// <summary>One page of positions in [from, to). Keep calling with continuationToken while hasMore is true.</summary>
    [HttpGet]
    public Task<VehiclePositionPageDto> Range(
        [FromRoute] Guid vehicleId,
        [FromQuery, BindRequired] DateTimeOffset from,
        [FromQuery, BindRequired] DateTimeOffset to,
        CancellationToken ct,
        [FromQuery] int pageSize = 500,
        [FromQuery] string? continuationToken = null,
        [FromQuery] TimeSeriesOrder order = TimeSeriesOrder.NewestFirst)
        => _mediator.Send(new GetVehiclePositionsQuery(vehicleId, from, to, pageSize, continuationToken, order), ct);

    /// <summary>Up to <c>count</c> newest positions, newest first.</summary>
    [HttpGet("latest")]
    public Task<IReadOnlyList<VehiclePositionDto>> Latest(
        [FromRoute] Guid vehicleId,
        CancellationToken ct,
        [FromQuery] int count = 1,
        [FromQuery] DateTimeOffset? since = null)
        => _mediator.Send(new GetLatestVehiclePositionsQuery(vehicleId, count, since), ct);
}

/// <summary>
/// Maps telemetry failures to HTTP: not configured → 503, validation → 400 (validation problem
/// details), a domain rule (e.g. latitude out of range) → 400.
/// </summary>
public sealed class TelemetryExceptionFilterAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        context.Result = context.Exception switch
        {
            TelemetryNotConfiguredException ex => Problem(StatusCodes.Status503ServiceUnavailable, "Telemetry not configured", ex.Message, TelemetryNotConfiguredException.Code),
            CommandValidationException ex => Validation(ex.Errors),
            QueryValidationException ex => Validation(ex.Errors),
            DomainException ex => Problem(StatusCodes.Status400BadRequest, "Invalid position", ex.Message, ex.Code),
            _ => null,
        };
        context.ExceptionHandled = context.Result != null;
    }

    private static ObjectResult Problem(int status, string title, string detail, string? code)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        if (code != null)
            problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status };
    }

    private static ObjectResult Validation(IEnumerable<ValidationFailure> failures)
    {
        var problem = new ValidationProblemDetails(failures
            .GroupBy(f => f.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).ToArray()))
        {
            Status = StatusCodes.Status400BadRequest,
        };
        return new BadRequestObjectResult(problem);
    }
}
