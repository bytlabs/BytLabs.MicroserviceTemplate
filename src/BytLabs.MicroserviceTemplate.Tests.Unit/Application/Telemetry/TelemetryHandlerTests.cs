using BytLabs.Application.CQS.Commands;
using BytLabs.Application.CQS.Queries;
using BytLabs.Application.DataAccess.TimeSeries;
using BytLabs.Domain.Exceptions;
using BytLabs.MicroserviceTemplate.Application.Telemetry.Commands.RecordVehiclePositions;
using BytLabs.MicroserviceTemplate.Application.Telemetry.Queries;
using BytLabs.MicroserviceTemplate.Domain.Telemetry;
using Moq;

namespace BytLabs.MicroserviceTemplate.Tests.Unit.Application.Telemetry;

public class TelemetryHandlerTests
{
    private readonly Mock<ITimeSeriesRepository<VehiclePosition, VehicleSeriesKey>> _repo = new();
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    private static PositionInput Input(int minute) => new(T0.AddMinutes(minute), 51.5, -0.12, 40, 90);

    private static VehiclePosition Point(Guid vehicleId, int minute) =>
        new(vehicleId, T0.AddMinutes(minute), 51.5 + minute / 100.0, -0.12, 40, 90);

    private RecordVehiclePositionsCommandHandler RecordHandler() =>
        new(_repo.Object, new RecordVehiclePositionsCommandValidator());

    [Fact]
    public async Task Record_appends_all_positions_as_one_batch()
    {
        var vehicleId = Guid.NewGuid();
        IReadOnlyCollection<VehiclePosition>? appended = null;
        _repo.Setup(r => r.AppendBatchAsync(It.IsAny<IReadOnlyCollection<VehiclePosition>>(), It.IsAny<CancellationToken>()))
             .Callback((IReadOnlyCollection<VehiclePosition> points, CancellationToken _) => appended = points)
             .Returns(Task.CompletedTask);

        var result = await RecordHandler().Handle(
            new RecordVehiclePositionsCommand(vehicleId, [Input(0), Input(1), Input(2)]), CancellationToken.None);

        result.Recorded.Should().Be(3);
        _repo.Verify(r => r.AppendBatchAsync(It.IsAny<IReadOnlyCollection<VehiclePosition>>(), It.IsAny<CancellationToken>()), Times.Once);
        appended.Should().HaveCount(3);
        appended!.Should().OnlyContain(p => p.VehicleId == vehicleId);
        appended!.Select(p => p.Timestamp).Should().Equal(T0, T0.AddMinutes(1), T0.AddMinutes(2));
    }

    [Fact]
    public async Task Record_rejects_empty_and_over_1000()
    {
        var validator = new RecordVehiclePositionsCommandValidator();
        var vehicleId = Guid.NewGuid();

        var empty = new RecordVehiclePositionsCommand(vehicleId, []);
        var tooMany = new RecordVehiclePositionsCommand(vehicleId, Enumerable.Range(0, 1001).Select(Input).ToList());
        var exactly1000 = new RecordVehiclePositionsCommand(vehicleId, Enumerable.Range(0, 1000).Select(Input).ToList());

        (await validator.ValidateAsync(empty)).IsValid.Should().BeFalse();
        (await validator.ValidateAsync(tooMany)).IsValid.Should().BeFalse();
        (await validator.ValidateAsync(exactly1000)).IsValid.Should().BeTrue();

        // The command is not an ICommandBase (see RecordVehiclePositionsCommand), so the pipeline's
        // command validation decorator does not run for it: the handler validates itself.
        var act = () => RecordHandler().Handle(empty, CancellationToken.None);
        await act.Should().ThrowAsync<CommandValidationException>();
        _repo.Verify(r => r.AppendBatchAsync(It.IsAny<IReadOnlyCollection<VehiclePosition>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Record_rejects_a_null_position_entry_instead_of_failing_with_a_null_reference()
    {
        var command = new RecordVehiclePositionsCommand(Guid.NewGuid(), [Input(0), null!]);

        (await new RecordVehiclePositionsCommandValidator().ValidateAsync(command)).IsValid.Should().BeFalse();
        var act = () => RecordHandler().Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<CommandValidationException>();
    }

    [Fact]
    public void Position_with_latitude_91_is_rejected()
    {
        var act = () => new VehiclePosition(Guid.NewGuid(), T0, 91, 0, null, null);
        act.Should().Throw<DomainException>();

        var badLongitude = () => new VehiclePosition(Guid.NewGuid(), T0, 0, -180.5, null, null);
        badLongitude.Should().Throw<DomainException>();

        var emptyVehicle = () => new VehiclePosition(Guid.Empty, T0, 0, 0, null, null);
        emptyVehicle.Should().Throw<DomainException>();
    }

    [Fact]
    public async Task Query_passes_range_and_token_through_and_maps_page()
    {
        var vehicleId = Guid.NewGuid();
        var from = T0;
        var to = T0.AddDays(1);
        TimeSeriesQuery? seen = null;
        _repo.Setup(r => r.QueryRangeAsync(new VehicleSeriesKey(vehicleId), It.IsAny<TimeSeriesQuery>(), It.IsAny<CancellationToken>()))
             .Callback((VehicleSeriesKey _, TimeSeriesQuery q, CancellationToken _) => seen = q)
             .ReturnsAsync(new TimeSeriesPage<VehiclePosition>([Point(vehicleId, 2), Point(vehicleId, 1)], "next"));

        var handler = new GetVehiclePositionsQueryHandler(_repo.Object);
        var dto = await handler.Handle(new GetVehiclePositionsQuery(vehicleId, from, to, 50, "tok"), CancellationToken.None);

        seen.Should().Be(new TimeSeriesQuery(from, to, 50, "tok", TimeSeriesOrder.NewestFirst));
        dto.HasMore.Should().BeTrue();
        dto.ContinuationToken.Should().Be("next");
        dto.Items.Select(i => i.Timestamp).Should().Equal(T0.AddMinutes(2), T0.AddMinutes(1));
        dto.Items.Should().OnlyContain(i => i.VehicleId == vehicleId && i.Timestamp.Offset == TimeSpan.Zero);
    }

    [Fact]
    public async Task Query_maps_a_malformed_token_to_a_validation_error()
    {
        var vehicleId = Guid.NewGuid();
        _repo.Setup(r => r.QueryRangeAsync(It.IsAny<VehicleSeriesKey>(), It.IsAny<TimeSeriesQuery>(), It.IsAny<CancellationToken>()))
             .ThrowsAsync(new ArgumentException("bad token"));

        var act = () => new GetVehiclePositionsQueryHandler(_repo.Object)
            .Handle(new GetVehiclePositionsQuery(vehicleId, T0, T0.AddDays(1), 50, "garbage"), CancellationToken.None);

        (await act.Should().ThrowAsync<QueryValidationException>())
            .Which.Errors.Should().ContainSingle(e => e.PropertyName == nameof(GetVehiclePositionsQuery.ContinuationToken));
    }

    [Fact]
    public async Task Query_with_from_after_to_fails_validation()
    {
        var validator = new GetVehiclePositionsQueryValidator();
        var vehicleId = Guid.NewGuid();

        (await validator.ValidateAsync(new GetVehiclePositionsQuery(vehicleId, T0.AddDays(1), T0))).IsValid.Should().BeFalse();
        (await validator.ValidateAsync(new GetVehiclePositionsQuery(vehicleId, T0, T0))).IsValid.Should().BeFalse();
        (await validator.ValidateAsync(new GetVehiclePositionsQuery(vehicleId, T0, T0.AddDays(1), 5001))).IsValid.Should().BeFalse();
        (await validator.ValidateAsync(new GetVehiclePositionsQuery(vehicleId, T0, T0.AddDays(1), 0))).IsValid.Should().BeFalse();
        (await validator.ValidateAsync(new GetVehiclePositionsQuery(vehicleId, T0, T0.AddDays(1), 5000))).IsValid.Should().BeTrue();

        var latest = new GetLatestVehiclePositionsQueryValidator();
        (await latest.ValidateAsync(new GetLatestVehiclePositionsQuery(vehicleId, 0))).IsValid.Should().BeFalse();
        (await latest.ValidateAsync(new GetLatestVehiclePositionsQuery(vehicleId, 5001))).IsValid.Should().BeFalse();
        (await latest.ValidateAsync(new GetLatestVehiclePositionsQuery(vehicleId))).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Latest_maps_points_in_repository_order()
    {
        var vehicleId = Guid.NewGuid();
        var since = T0.AddHours(-1);
        _repo.Setup(r => r.LatestAsync(new VehicleSeriesKey(vehicleId), 3, since, It.IsAny<CancellationToken>()))
             .ReturnsAsync([Point(vehicleId, 5), Point(vehicleId, 3), Point(vehicleId, 4)]);

        var handler = new GetLatestVehiclePositionsQueryHandler(_repo.Object);
        var items = await handler.Handle(new GetLatestVehiclePositionsQuery(vehicleId, 3, since), CancellationToken.None);

        items.Select(i => i.Timestamp).Should().Equal(T0.AddMinutes(5), T0.AddMinutes(3), T0.AddMinutes(4));
        items[0].Latitude.Should().Be(51.55);
        items[0].SpeedKph.Should().Be(40);
    }

    [Theory]
    [InlineData("default timestamp")]
    [InlineData("future timestamp")]
    [InlineData("negative speed")]
    [InlineData("heading 360")]
    [InlineData("negative heading")]
    public async Task Record_rejects_implausible_positions(string defect)
    {
        var now = DateTimeOffset.UtcNow;
        var position = defect switch
        {
            "default timestamp" => new PositionInput(default, 51.5, -0.12),
            "future timestamp" => new PositionInput(now.AddHours(1), 51.5, -0.12),
            "negative speed" => new PositionInput(now, 51.5, -0.12, SpeedKph: -1),
            "heading 360" => new PositionInput(now, 51.5, -0.12, Heading: 360),
            "negative heading" => new PositionInput(now, 51.5, -0.12, Heading: -0.1),
            _ => throw new ArgumentOutOfRangeException(nameof(defect))
        };

        var result = await new RecordVehiclePositionsCommandValidator()
            .ValidateAsync(new RecordVehiclePositionsCommand(Guid.NewGuid(), [position]));

        result.IsValid.Should().BeFalse(defect);
    }

    [Fact]
    public async Task Record_accepts_a_plausible_position_a_little_ahead_of_the_server_clock()
    {
        var position = new PositionInput(DateTimeOffset.UtcNow.AddMinutes(2), 51.5, -0.12, SpeedKph: 0, Heading: 359.9);

        var result = await new RecordVehiclePositionsCommandValidator()
            .ValidateAsync(new RecordVehiclePositionsCommand(Guid.NewGuid(), [position]));

        result.IsValid.Should().BeTrue();
    }
}
