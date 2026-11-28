using JobDrop.Domain.Common;

namespace JobDrop.Infrastructure.Common;

public sealed class SystemDateTimeProvider : JobDrop.Domain.Common.IDateTimeProvider
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

