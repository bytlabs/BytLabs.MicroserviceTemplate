using HotChocolate.Authorization;
using BytLabs.Api.Graphql.ErrorTypes.Business;
using BytLabs.Api.Graphql.ErrorTypes.Validation;
using BytLabs.MicroserviceTemplate.Application.Telemetry.Commands.RecordVehiclePositions;
using HotChocolate;
using HotChocolate.Types;
using MediatR;

namespace BytLabs.MicroserviceTemplate.Api.Graphql.Mutations
{
    public partial class Mutation
    {
        // Appends positions to the vehicle's series on the Telemetry (Cassandra) source. Idempotent:
        // re-sending the same reading overwrites it. Runs outside the primary store's transaction.
        [Error(typeof(BusinessError))]
        [Error(typeof(ValidationError))]
        [Authorize]
        public async Task<RecordVehiclePositionsResult> RecordVehiclePositions(
            RecordVehiclePositionsCommand input, [Service] IMediator mediator, CancellationToken cancellationToken)
            => await mediator.Send(input, cancellationToken);
    }
}
