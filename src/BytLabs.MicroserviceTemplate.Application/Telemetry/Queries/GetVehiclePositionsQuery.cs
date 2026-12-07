using BytLabs.Application.CQS.Queries;
using BytLabs.Application.DataAccess.TimeSeries;
using BytLabs.MicroserviceTemplate.Application.Telemetry.Dtos;
using FluentValidation;

namespace BytLabs.MicroserviceTemplate.Application.Telemetry.Queries
{
    /// <summary>One page of a vehicle's positions in <c>[From, To)</c>, newest first by default.</summary>
    public record GetVehiclePositionsQuery(
        Guid VehicleId,
        DateTimeOffset From,
        DateTimeOffset To,
        int PageSize = 500,
        string? ContinuationToken = null,
        TimeSeriesOrder Order = TimeSeriesOrder.NewestFirst) : IQuery<VehiclePositionPageDto>;

    public class GetVehiclePositionsQueryValidator : AbstractValidator<GetVehiclePositionsQuery>
    {
        public GetVehiclePositionsQueryValidator()
        {
            RuleFor(q => q.VehicleId).NotEmpty();
            RuleFor(q => q.From).LessThan(q => q.To).WithMessage("'From' must be before 'To'.");
            RuleFor(q => q.PageSize).InclusiveBetween(1, TimeSeriesQuery.MaxPageSize);
            RuleFor(q => q.Order).IsInEnum();
        }
    }
}
