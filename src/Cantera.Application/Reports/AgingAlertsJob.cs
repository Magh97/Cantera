namespace Cantera.Application.Reports;

/// <summary>
/// V2-099. The aging alert pass: an active application over its stage target notifies the assigned
/// recruiter once per stay, leaves the notice in the centre and writes the process event.
/// </summary>
public interface IAgingAlertsJob
{
    Task<int> RunAsync(CancellationToken cancellationToken);
}
