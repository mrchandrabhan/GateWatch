using GateWatch.Core;
using GateWatch.Grpc;
using Grpc.Core;

namespace GateWatch.Api;

public sealed class GrpcIngest(IngestService ingest, ApiKeyValidator apiKey) : EventIngest.EventIngestBase
{
    public override async Task<SubmitReply> Submit(BadgeEvent request, ServerCallContext context)
    {
        RequireApiKey(context);

        var error = TryMap(request, out var accessEvent)
            ? await ingest.SubmitAsync(accessEvent!, context.CancellationToken)
            : "id must be a GUID and occurred_at is required.";

        return error is null
            ? new SubmitReply { Id = request.Id }
            : throw new RpcException(new Status(StatusCode.InvalidArgument, error));
    }

    public override async Task<StreamSummary> SubmitStream(
        IAsyncStreamReader<BadgeEvent> requestStream,
        ServerCallContext context)
    {
        RequireApiKey(context);

        var summary = new StreamSummary();
        await foreach (var request in requestStream.ReadAllAsync(context.CancellationToken))
        {
            var accepted = TryMap(request, out var accessEvent)
                && await ingest.SubmitAsync(accessEvent!, context.CancellationToken) is null;

            if (accepted)
            {
                summary.Accepted++;
            }
            else
            {
                summary.Rejected++;
            }
        }

        return summary;
    }

    private static bool TryMap(BadgeEvent request, out AccessEvent? accessEvent)
    {
        accessEvent = null;
        if (!Guid.TryParse(request.Id, out var id) || request.OccurredAt is null)
        {
            return false;
        }

        accessEvent = new AccessEvent
        {
            Id = id,
            BadgeId = request.BadgeId,
            DoorId = request.DoorId,
            OccurredAt = request.OccurredAt.ToDateTimeOffset(),
            Granted = request.Granted,
        };
        return true;
    }

    private void RequireApiKey(ServerCallContext context)
    {
        if (!apiKey.IsValid(context.RequestHeaders.GetValue(ApiKeyValidator.HeaderName)))
        {
            throw new RpcException(new Status(StatusCode.Unauthenticated, "A valid x-api-key header is required."));
        }
    }
}
