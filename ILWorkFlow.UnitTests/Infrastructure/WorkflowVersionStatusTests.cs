
namespace ILWorkFlow.UnitTests.Infrastructure;

public class WorkflowVersionStatusTests
{
    [Theory]
    [InlineData(false, 3, 2, "Draft")]      // not published yet
    [InlineData(true, 2, 2, "Published")]   // the newest published version: new tickets start on it
    [InlineData(true, 1, 2, "Retired")]     // published before, replaced by version 2
    [InlineData(true, 1, null, "Retired")]  // unpublished: final
    [InlineData(false, 1, null, "Draft")]   // nothing published at all
    public void A_version_status_follows_publishing(bool frozen, int version, int? latestPublished, string expected) =>
        Assert.Equal(expected, WorkflowConfigurationService.VersionStatus(frozen, version, latestPublished));
}
