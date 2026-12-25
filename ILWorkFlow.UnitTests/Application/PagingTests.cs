using ILWorkFlow.Contracts.Common;
using ILWorkFlow.Contracts.SharedContracts;

namespace ILWorkFlow.UnitTests.Application;

public class PagingTests
{
    private static readonly int[] Five = [1, 2, 3, 4, 5];

    [Fact]
    public void A_page_holds_its_slice_and_the_total()
    {
        Assert.Equal(new[] { 3, 4 }, Paging.Of(Five, 2, 2).Items);
        Assert.Equal(new[] { 5 }, Paging.Of(Five, 3, 2).Items);
        Assert.Empty(Paging.Of(Five, 4, 2).Items);
        Assert.Equal(5, Paging.Of(Five, 4, 2).TotalCount);
    }

    [Theory]
    [InlineData(0, 10, "page_no must be 1 or more.")]
    [InlineData(1, 0, "page_size must be between 1 and 100.")]
    [InlineData(1, 101, "page_size must be between 1 and 100.")]
    public void Out_of_range_paging_is_a_400(int pageNo, int pageSize, string message) =>
        Assert.Equal(message, Assert.Throws<DomainException>(() => Paging.Check(pageNo, pageSize)).Message);
}
