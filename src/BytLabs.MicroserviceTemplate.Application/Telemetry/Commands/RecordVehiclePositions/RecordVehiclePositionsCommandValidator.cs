using FluentValidation;

namespace BytLabs.MicroserviceTemplate.Application.Telemetry.Commands.RecordVehiclePositions
{
    public class RecordVehiclePositionsCommandValidator : AbstractValidator<RecordVehiclePositionsCommand>
    {
        public const int MaxPositions = 1000;

        public RecordVehiclePositionsCommandValidator()
        {
            RuleFor(c => c.VehicleId).NotEmpty();
            RuleFor(c => c.Positions)
                .NotNull()
                .Must(p => p is { Count: >= 1 and <= MaxPositions })
                .WithMessage($"Send between 1 and {MaxPositions} positions.");
            RuleForEach(c => c.Positions).NotNull();
        }
    }
}
