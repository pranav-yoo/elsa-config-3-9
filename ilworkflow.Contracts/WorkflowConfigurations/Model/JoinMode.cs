namespace IlWorkflow.Contracts.WorkflowConfigurations.Model;

/// <summary>How a stage that several parallel branches lead to is opened: after every branch (All) or after the first one (Any).</summary>
public enum JoinMode { All, Any }
