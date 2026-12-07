namespace Cantera.Application.Org.Employees;

/// <summary>
/// V2-076 and V2-077. The worker pass that honors the departures a record already carries: an
/// approved future termination and the last day of a temporary contract are the same date here.
/// </summary>
public interface ICloseScheduledEmployeesJob
{
    Task<int> RunAsync(CancellationToken cancellationToken);
}
