using ILWorkFlow.Infrastructure.Interface;
using ILWorkFlow.Infrastructure.Persistence.Entities;

namespace ILWorkFlow.UnitTests.Infrastructure;

/// <summary>With the Kafka audit on, a step travels as an AuditMessage and the consumer writes it back as a stage_submissions row.</summary>
public class AuditMessageTests
{
    private static readonly WorkflowInstanceRecord Row = new()
    {
        InstanceNumber = "2612000001", WorkFlowDefinitionId = "claims", AttributeConfigVersion = 3, RowVersion = 7
    };

    private static StageSubmission Step() => new()
    {
        InstanceNumber = "2612000001", RowVersion = 7, SubmissionStageKey = "A", NextStageKeys = ["B"], SubmissionAction = "APPROVE",
        SubmissionRemark = "fine", SubmittedBy = "alice-id", SubmittedByGroup = "g-alice",
        SubmittedPayload = """[{"section_code":"MAIN","attributes":[]}]""", ElsaSyncStatus = "DONE",
        CreatedAt = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero)
    };

    [Fact]
    public void A_step_survives_the_trip_through_Kafka()
    {
        var sent = AuditMessage.From(Step(), Row, replaceIndex: true);
        var received = AuditMessage.Deserialize(sent.Serialize());

        Assert.Equal(sent with { NextStageKeys = null }, received with { NextStageKeys = null }); // arrays compare by reference
        Assert.Equal(["B"], received.NextStageKeys!);
        Assert.Equal(("claims", 3, true), (received.WorkflowDefinitionId, received.AttributeConfigVersion, received.ReplaceIndex));

        var stored = received.ToSubmission();
        var expected = Step();
        Assert.Equal((expected.InstanceNumber, expected.RowVersion, expected.SubmissionStageKey, expected.SubmissionAction, expected.SubmissionRemark,
                expected.SubmittedBy, expected.SubmittedByGroup, expected.SubmittedPayload, expected.ElsaSyncStatus, expected.CreatedAt),
            (stored.InstanceNumber, stored.RowVersion, stored.SubmissionStageKey, stored.SubmissionAction, stored.SubmissionRemark,
                stored.SubmittedBy, stored.SubmittedByGroup, stored.SubmittedPayload, stored.ElsaSyncStatus, stored.CreatedAt));
        Assert.Equal(["B"], stored.NextStageKeys!);
        Assert.Equal(0, stored.Id); // the database numbers the stored row
    }

    [Fact]
    public void A_step_without_its_own_row_version_takes_the_instances()
    {
        var step = Step();
        step.RowVersion = null;
        Assert.Equal(7, AuditMessage.From(step, Row, replaceIndex: false).RowVersion);
    }
}
