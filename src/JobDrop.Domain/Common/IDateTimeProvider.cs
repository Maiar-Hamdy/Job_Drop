namespace JobDrop.Domain.Common;

/// <summary>
/// Abstraction for current time to enable testability without violating Clean Architecture.
/// </summary>
public interface IDateTimeProvider
{
    DateTimeOffset UtcNow { get; }
}
