using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace OpenFlowErp.Infrastructure.Persistence;

/// <summary>
/// Stores <see cref="DateTimeOffset"/> as UTC ticks (INTEGER) so SQLite can translate comparisons and ordering.
/// Values are normalized to UTC on write and materialized with a zero offset on read.
/// </summary>
public sealed class UtcTicksDateTimeOffsetConverter : ValueConverter<DateTimeOffset, long>
{
    public UtcTicksDateTimeOffsetConverter()
        : base(
            value => value.UtcTicks,
            ticks => new DateTimeOffset(ticks, TimeSpan.Zero))
    {
    }
}
