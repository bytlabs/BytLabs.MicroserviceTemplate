using BytLabs.Application.CQS.Queries;
using BytLabs.Application.DataAccess.TimeSeries;
using BytLabs.MicroserviceTemplate.Application.Telemetry.Dtos;
using BytLabs.MicroserviceTemplate.Domain.Telemetry;

namespace BytLabs.MicroserviceTemplate.Application.Telemetry.Queries
{
    public class GetLatestVehiclePositionsQueryHandler : IQueryHandler<GetLatestVehiclePositionsQuery, IReadOnlyList<VehiclePositionDto>>
    {
        private readonly ITimeSeriesRepository<VehiclePosition, VehicleSeriesKey> _positions;

        public GetLatestVehiclePositionsQueryHandler(ITimeSeriesRepository<VehiclePosition, VehicleSeriesKey> positions)
            => _positions = positions;

        public async Task<IReadOnlyList<VehiclePositionDto>> Handle(GetLatestVehiclePositionsQuery request, CancellationToken cancellationToken)
        {
            var points = await _positions.LatestAsync(new VehicleSeriesKey(request.VehicleId), request.Count, request.Since, cancellationToken);
            return points.Select(VehiclePositionDto.ToDto).ToList();
        }
    }
}
