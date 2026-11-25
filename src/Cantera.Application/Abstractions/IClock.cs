namespace Cantera.Application.Abstractions;

/// <summary>
/// The only source of "now" in a use case. Injected so a test can move to minute 16
/// without waiting fifteen, and so the domain never reads the wall clock itself.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
