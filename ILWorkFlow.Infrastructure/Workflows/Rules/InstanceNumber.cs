namespace ILWorkFlow.Infrastructure.Workflows.Rules;

/// <summary>
/// A workflow instance's number: two-digit year, month, then a six-digit counter that restarts every month
/// (2612000001 is December 2026's first). The counter itself lives in il_workflow.instance_number_counters.
/// </summary>
public static class InstanceNumber
{
    private const int CounterDigits = 1_000_000;

    /// <summary>The counter's month, for example 2612.</summary>
    // shortcut: months turn over at UTC midnight; pass a local time here if numbers must follow the office's calendar.
    public static int Month(DateTimeOffset now) => now.UtcDateTime.Year % 100 * 100 + now.UtcDateTime.Month;

    /// <summary>Always ten digits, so ordering the text orders the numbers.</summary>
    public static string Compose(int month, int counter) => counter is > 0 and < CounterDigits
        ? $"{month:D4}{counter:D6}"
        : throw new DomainException(ErrorCode.Conflict, $"Instance numbers for month {month} are used up.");
}
