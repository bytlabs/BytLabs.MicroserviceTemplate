using FluentValidation;

namespace BytLabs.MicroserviceTemplate.Application.Telemetry.Commands.RecordVehiclePositions
{
    public class RecordVehiclePositionsCommandValidator : AbstractValidator<RecordVehiclePositionsCommand>
    {
        public const int MaxPositions = 1000;

        /// <summary>How far ahead of the server clock a device's timestamp may be (clock skew).</summary>
        public static readonly TimeSpan MaxClockSkew = TimeSpan.FromMinutes(5);

        public RecordVehiclePositionsCommandValidator()
        {
            RuleFor(c => c.VehicleId).NotEmpty();
            RuleFor(c => c.Positions)
                .NotNull()
                .Must(p => p is { Count: >= 1 and <= MaxPositions })
                .WithMessage($"Send between 1 and {MaxPositions} positions.");
            RuleForEach(c => c.Positions).NotNull().ChildRules(position =>
            {
                position.RuleFor(p => p.Timestamp)
                    .NotEqual(default(DateTimeOffset)).WithMessage("'Timestamp' is required.")
                    .Must(t => t <= DateTimeOffset.UtcNow + MaxClockSkew)
                    .WithMessage($"'Timestamp' cannot be more than {MaxClockSkew.TotalMinutes:0} minutes in the future.");
                position.RuleFor(p => p.SpeedKph).GreaterThanOrEqualTo(0).When(p => p.SpeedKph.HasValue);
                position.RuleFor(p => p.Heading)
                    .GreaterThanOrEqualTo(0).LessThan(360).When(p => p.Heading.HasValue)
                    .WithMessage("'Heading' must be in [0, 360) degrees.");
            });
        }
    }
}
