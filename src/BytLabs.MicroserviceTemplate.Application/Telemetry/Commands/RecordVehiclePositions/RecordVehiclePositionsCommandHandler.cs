using BytLabs.Application.CQS.Commands;
using BytLabs.Application.DataAccess.TimeSeries;
using BytLabs.MicroserviceTemplate.Domain.Telemetry;
using FluentValidation;
using MediatR;

namespace BytLabs.MicroserviceTemplate.Application.Telemetry.Commands.RecordVehiclePositions
{
    public class RecordVehiclePositionsCommandHandler : IRequestHandler<RecordVehiclePositionsCommand, RecordVehiclePositionsResult>
    {
        private readonly ITimeSeriesRepository<VehiclePosition, VehicleSeriesKey> _positions;
        private readonly IValidator<RecordVehiclePositionsCommand> _validator;

        public RecordVehiclePositionsCommandHandler(
            ITimeSeriesRepository<VehiclePosition, VehicleSeriesKey> positions,
            IValidator<RecordVehiclePositionsCommand> validator)
        {
            _positions = positions;
            _validator = validator;
        }

        public async Task<RecordVehiclePositionsResult> Handle(RecordVehiclePositionsCommand request, CancellationToken cancellationToken)
        {
            // Not an ICommandBase (see RecordVehiclePositionsCommand), so validate here.
            var validation = await _validator.ValidateAsync(request, cancellationToken);
            if (!validation.IsValid)
                throw new CommandValidationException(new ValidationException(validation.Errors).Message, validation.Errors);

            // The VehiclePosition constructor enforces the coordinate rules (DomainException).
            var points = request.Positions
                .Select(p => new VehiclePosition(request.VehicleId, p.Timestamp, p.Latitude, p.Longitude, p.SpeedKph, p.Heading))
                .ToList();

            await _positions.AppendBatchAsync(points, cancellationToken);
            return new RecordVehiclePositionsResult(points.Count);
        }
    }
}
