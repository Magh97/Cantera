using Cantera.Application.Abstractions;
using Cantera.Application.Requests;
using Cantera.Domain.Common;
using Microsoft.Extensions.Logging;

namespace Cantera.Infrastructure.Requests;

/// <summary>
/// V2-048. The scheduled pass: every due draft is sent through the same service as a manual
/// submission, so the automatic level, the notice and the trail cannot differ between the two. A
/// request that cannot be sent stays scheduled and is logged instead of being lost.
/// </summary>
public sealed class EfSendScheduledRequestsJob(
    IRequestDirectory requests,
    RequestSendService sender,
    IClock clock,
    ILogger<EfSendScheduledRequestsJob> logger) : ISendScheduledRequestsJob
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var due = await requests.DueScheduledAsync(clock.UtcNow, cancellationToken);
        var sent = 0;

        foreach (var request in due)
        {
            try
            {
                await sender.SendAsync(request, clock.UtcNow, cancellationToken);
                sent++;
            }
            catch (DomainException failure)
            {
                logger.LogWarning(
                    failure,
                    "The scheduled request {RequestId} could not be sent: {Code}.",
                    request.Id,
                    failure.Code);
            }
        }

        return sent;
    }
}
