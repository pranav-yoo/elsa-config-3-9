namespace IlWorkflow.Infrastructure.Workflows;

/// <summary>
/// Names of the outcome ports used in the generated flowchart.
/// A normal review task leaves through a port named after the pressed action key (APPROVE, REFER_UW, ...).
/// </summary>
public static class StagePorts
{
    /// <summary>A correction task was resubmitted by the requester.</summary>
    public const string Resubmit = "Resubmit";

    /// <summary>A parallel fork is done and the ticket continues at the join stage.</summary>
    public const string Continue = "Continue";

    /// <summary>A branch of a parallel fork ended the ticket.</summary>
    public const string End = "End";
}
