using BytLabs.Application.CQS.Queries;
using BytLabs.Application.DataAccess.TimeSeries;
using BytLabs.MicroserviceTemplate.Application.Telemetry.Dtos;
using FluentValidation;

namespace BytLabs.MicroserviceTemplate.Application.Telemetry.Queries
{
    /// <summary>
    /// Up to <see cref="Count"/> newest positions of a vehicle, newest first. Looks back at most the
    /// series' maximum look-back (30 days by default), or only to <see cref="Since"/> when that is later.
    /// </summary>
    public record GetLatestVehiclePositionsQuery(Guid VehicleId, int Count = 1, DateTimeOffset? Since = null)
        : IQuery<IReadOnlyList<VehiclePositionDto>>;

    public class GetLatestVehiclePositionsQueryValidator : AbstractValidator<GetLatestVehiclePositionsQuery>
    {
        public GetLatestVehiclePositionsQueryValidator()
        {
            RuleFor(q => q.VehicleId).NotEmpty();
            RuleFor(q => q.Count).InclusiveBetween(1, TimeSeriesQuery.MaxPageSize);
        }
    }
}
