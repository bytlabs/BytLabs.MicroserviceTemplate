using BytLabs.Application.CQS.Queries;
using BytLabs.Application.DataAccess.TimeSeries;
using BytLabs.MicroserviceTemplate.Application.Telemetry.Dtos;
using BytLabs.MicroserviceTemplate.Domain.Telemetry;
using FluentValidation.Results;

namespace BytLabs.MicroserviceTemplate.Application.Telemetry.Queries
{
    public class GetVehiclePositionsQueryHandler : IQueryHandler<GetVehiclePositionsQuery, VehiclePositionPageDto>
    {
        private readonly ITimeSeriesRepository<VehiclePosition, VehicleSeriesKey> _positions;

        public GetVehiclePositionsQueryHandler(ITimeSeriesRepository<VehiclePosition, VehicleSeriesKey> positions)
            => _positions = positions;

        public async Task<VehiclePositionPageDto> Handle(GetVehiclePositionsQuery request, CancellationToken cancellationToken)
        {
            var query = new TimeSeriesQuery(request.From, request.To, request.PageSize, request.ContinuationToken, request.Order);

            TimeSeriesPage<VehiclePosition> page;
            try
            {
                page = await _positions.QueryRangeAsync(new VehicleSeriesKey(request.VehicleId), query, cancellationToken);
            }
            catch (ArgumentException ex) when (request.ContinuationToken != null && ex is not ArgumentOutOfRangeException)
            {
                // The token is opaque and only valid for the query that produced it: a caller error, not a 500.
                var failure = new ValidationFailure(nameof(GetVehiclePositionsQuery.ContinuationToken),
                    "The continuation token is malformed or belongs to a different query.");
                throw new QueryValidationException(failure.ErrorMessage, [failure]);
            }

            return new VehiclePositionPageDto(
                page.Items.Select(VehiclePositionDto.ToDto).ToList(),
                page.ContinuationToken,
                page.HasMore);
        }
    }
}
