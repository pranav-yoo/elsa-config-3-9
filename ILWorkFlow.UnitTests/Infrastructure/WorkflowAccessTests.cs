using ILWorkFlow.Infrastructure.Authorization;

namespace ILWorkFlow.UnitTests.Infrastructure;

/// <summary>Who may raise, read and list tickets, decided from the caller and the workflow's setup alone.</summary>
public class WorkflowAccessTests
{
    private static Caller User(string id, string[]? groups = null, params string[] permissions) =>
        new(id, "", (groups ?? []).ToHashSet(), permissions, true);

    private static readonly WorkflowSetup Setup = SetupFactory.TwoStages();

    [Fact]
    public void Requester_reads_own_ticket_and_a_stranger_does_not()
    {
        Assert.True(WorkflowAccess.CanRead(User("u1"), "u1", Setup));
        Assert.False(WorkflowAccess.CanRead(User("u2"), "u1", Setup));
    }

    [Fact]
    public void Monitor_group_member_reads_any_ticket_of_the_workflow()
    {
        var monitored = Setup with { MonitorGroups = ["g-audit"] };
        Assert.True(WorkflowAccess.CanRead(User("u2", ["g-audit"]), "u1", monitored));
        Assert.False(WorkflowAccess.CanRead(User("u2", ["g-other"]), "u1", monitored));
        Assert.False(WorkflowAccess.CanRead(User("u2", ["g-audit"]), "u1", Setup)); // no monitor groups set
    }

    [Fact]
    public void Configurator_reads_any_ticket()
    {
        Assert.True(WorkflowAccess.CanRead(User("admin", null, "workflows/definitions:write"), "u1", Setup));
        Assert.True(WorkflowAccess.CanRead(User("admin", null, "*"), "u1", Setup));
    }

    private const string Execute = "workflows/definitions:execute";

    [Fact]
    public void Without_requester_groups_anyone_with_execute_may_raise()
    {
        Assert.True(WorkflowAccess.CanRaise(User("u1", null, Execute), Setup));
        Assert.False(WorkflowAccess.CanRaise(User("u1"), Setup));
    }

    [Fact]
    public void With_requester_groups_only_members_or_configurators_may_raise()
    {
        var limited = Setup with { RequesterGroups = ["g-sales"] };
        Assert.True(WorkflowAccess.CanRaise(User("u1", ["g-sales"], Execute), limited));
        Assert.False(WorkflowAccess.CanRaise(User("u1", ["g-other"], Execute), limited));
        Assert.True(WorkflowAccess.CanRaise(User("admin", null, Execute, "workflows/definitions:write"), limited));
        Assert.False(WorkflowAccess.CanRaise(User("u1", ["g-sales"]), limited)); // a member still needs execute
    }

    [Fact]
    public void Only_configurators_list_every_ticket()
    {
        Assert.True(WorkflowAccess.CanListAll(User("admin", null, "workflows/definitions:write")));
        Assert.False(WorkflowAccess.CanListAll(User("u1", null, Execute)));
    }
}
