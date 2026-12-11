using ILWorkFlow.Core.WorkflowInstances;

namespace ILWorkFlow.UnitTests.Core;

public class InstanceNumberTests
{
    [Fact]
    public void The_month_is_two_digit_year_and_month() =>
        Assert.Equal(2612, InstanceNumber.Month(new DateTimeOffset(2026, 12, 9, 23, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void The_number_is_the_month_then_a_six_digit_counter() => Assert.Equal(2612000001L, InstanceNumber.Compose(2612, 1));

    [Fact]
    public void January_keeps_its_leading_zero_month() => Assert.Equal(2701000042L, InstanceNumber.Compose(2701, 42));

    [Fact]
    public void A_month_holds_at_most_999999_instances() =>
        Assert.Equal(ErrorCode.Conflict, Assert.Throws<DomainException>(() => InstanceNumber.Compose(2612, 1_000_000)).Error.Code);
}
