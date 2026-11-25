using Cantera.Application.Abstractions;

namespace Cantera.Infrastructure.Identity;

/// <summary>The wall clock, and the only place the application reads it.</summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
