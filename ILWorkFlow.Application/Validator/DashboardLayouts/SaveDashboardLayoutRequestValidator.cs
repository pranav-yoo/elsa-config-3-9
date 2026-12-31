using FluentValidation;
using ILWorkFlow.Contracts.DashboardLayouts;
using ILWorkFlow.Contracts.WorkFlow.Attributes;
namespace ILWorkFlow.Application.Validator.DashboardLayouts;

/// <summary>A save must place exactly the version's dashboard attributes, each once, each at its own sequence.</summary>
public sealed class SaveDashboardLayoutRequestValidator : AbstractValidator<SaveDashboardLayoutRequest>
{
    /// <summary>Only an ACTIVE attribute configuration (case-sensitive, as the office stores it) takes a layout: it can no
    /// longer change, so the layout never drifts from it.</summary>
    public static bool IsLocked(string status) => status == "ACTIVE";

    public SaveDashboardLayoutRequestValidator(IReadOnlyList<AttributeConfigurationAttribute> dashboardAttributes)
    {
        RuleFor(x => x.WorkflowDefinitionId).NotEmpty().OverridePropertyName("workflow_definition_id");
        RuleFor(x => x.AttributeVersionId).NotNull().GreaterThan(0).OverridePropertyName("attribute_version_id");
        RuleFor(x => x.DashboardConfig).NotNull().OverridePropertyName("dashboard_config");
        RuleFor(x => x.DashboardConfig!).Custom((columns, context) =>
        {
            var allowed = dashboardAttributes.Select(a => a.AttributeKey).ToHashSet();
            var placed = columns.Select(c => c.AttributeKey).ToList();
            foreach (var key in allowed.Where(key => !placed.Contains(key)))
                context.AddFailure("dashboard_config", $"Dashboard attribute '{key}' is missing.");
            foreach (var key in placed.Distinct().Where(key => !allowed.Contains(key)))
                context.AddFailure("dashboard_config", $"'{key}' is not a dashboard attribute of this version.");
            foreach (var key in placed.GroupBy(k => k).Where(g => g.Count() > 1 && allowed.Contains(g.Key)).Select(g => g.Key))
                context.AddFailure("dashboard_config", $"'{key}' is placed more than once.");
            foreach (var sequence in columns.GroupBy(c => c.Sequence).Where(g => g.Count() > 1).Select(g => g.Key))
                context.AddFailure("dashboard_config", $"Sequence {sequence} is used more than once.");
        }).When(x => x.DashboardConfig is not null);
    }
}
