using System.Security.Claims;
using IlWorkflow.Infrastructure.Authorization;
using IlWorkflow.Infrastructure.Groups;

namespace IlWorkflow.UnitTests.Infrastructure;

public class CallerTests
{
    private static ClaimsPrincipal Principal(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(claim => new Claim(claim.Type, claim.Value)), "test"));

    [Fact]
    public void Reads_id_tenant_groups_and_permissions_from_the_claims()
    {
        var caller = Caller.From(Principal(("sub", "u1"), ("tenant", "t1"), (GroupClaims.Type, "g1"), (GroupClaims.Type, "g2"),
            ("permissions", "user-tasks:view")));

        Assert.Equal("u1", caller.Id);
        Assert.Equal("t1", caller.Tenant);
        Assert.Equal(["g1", "g2"], caller.Groups.Order());
        Assert.True(caller.Can("user-tasks", "view"));
        Assert.False(caller.Can("user-tasks", "assign"));
    }

    [Fact]
    public void The_name_identifier_wins_over_sub_and_a_missing_tenant_is_the_default_organization()
    {
        var caller = Caller.From(Principal((ClaimTypes.NameIdentifier, "u1"), ("sub", "other")));

        Assert.Equal("u1", caller.Id);
        Assert.Equal("", caller.Tenant);
        Assert.Empty(caller.Groups);
    }

    [Theory]
    [InlineData("*", true)]
    [InlineData("workflows/*:*", true)]
    [InlineData("workflows/definitions:write", true)]
    [InlineData("workflows/definitions:execute", false)]
    public void A_configurator_holds_workflows_definitions_write_wildcards_included(string permission, bool expected) =>
        Assert.Equal(expected, Caller.From(Principal(("sub", "u1"), ("permissions", permission))).IsConfigurator);

    [Fact]
    public void An_anonymous_principal_is_never_a_configurator()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([new Claim("permissions", "*")])); // no authentication type

        Assert.False(Caller.From(anonymous).IsConfigurator);
    }
}
