using JobDrop.Domain.Common;
using JobDrop.Domain.Services;
using Xunit;

namespace JobDrop.Domain.UnitTests.Services;

public class SlaDeadlineCalculatorTests
{
    private readonly SlaDeadlineCalculator _calculator = new();
    private readonly TestDateTimeProvider _dateTimeProvider = new();

    private class TestDateTimeProvider : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public void CalculateDueAtUtc_ShouldAdd48Hours()
    {
        // Arrange
        var deliveredAt = new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
        _dateTimeProvider.UtcNow = deliveredAt;

        // Act
        var dueAt = _calculator.CalculateDueAtUtc(deliveredAt, _dateTimeProvider);

        // Assert
        Assert.Equal(deliveredAt.AddHours(48), dueAt);
    }

    [Fact]
    public void CalculateDueAtUtc_WithNullCalendar_ShouldUseStrict48Hours()
    {
        // Arrange
        var deliveredAt = new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
        _dateTimeProvider.UtcNow = deliveredAt;

        // Act
        var dueAt = _calculator.CalculateDueAtUtc(deliveredAt, _dateTimeProvider, calendar: null, holidays: null);

        // Assert
        Assert.Equal(deliveredAt.AddHours(48), dueAt);
    }

    [Fact]
    public void IsExpired_WhenCurrentTimeAfterDueAt_ShouldReturnTrue()
    {
        // Arrange
        var dueAt = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        _dateTimeProvider.UtcNow = new DateTimeOffset(2026, 11, 28, 13, 0, 0, TimeSpan.Zero);

        // Act
        var isExpired = _calculator.IsExpired(dueAt, _dateTimeProvider);

        // Assert
        Assert.True(isExpired);
    }

    [Fact]
    public void IsExpired_WhenCurrentTimeBeforeDueAt_ShouldReturnFalse()
    {
        // Arrange
        var dueAt = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        _dateTimeProvider.UtcNow = new DateTimeOffset(2026, 11, 28, 11, 0, 0, TimeSpan.Zero);

        // Act
        var isExpired = _calculator.IsExpired(dueAt, _dateTimeProvider);

        // Assert
        Assert.False(isExpired);
    }

    [Fact]
    public void GetRemainingSeconds_WhenNotExpired_ShouldReturnPositiveSeconds()
    {
        // Arrange
        var dueAt = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        _dateTimeProvider.UtcNow = new DateTimeOffset(2026, 11, 28, 11, 0, 0, TimeSpan.Zero);

        // Act
        var remaining = _calculator.GetRemainingSeconds(dueAt, _dateTimeProvider);

        // Assert
        Assert.Equal(3600, remaining); // 1 hour = 3600 seconds
    }

    [Fact]
    public void GetRemainingSeconds_WhenExpired_ShouldReturnZero()
    {
        // Arrange
        var dueAt = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        _dateTimeProvider.UtcNow = new DateTimeOffset(2026, 11, 28, 13, 0, 0, TimeSpan.Zero);

        // Act
        var remaining = _calculator.GetRemainingSeconds(dueAt, _dateTimeProvider);

        // Assert
        Assert.Equal(0, remaining);
    }
}
