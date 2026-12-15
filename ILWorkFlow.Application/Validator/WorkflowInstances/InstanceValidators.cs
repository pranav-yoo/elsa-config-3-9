using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using ILWorkFlow.Contracts.WorkFlow.Attributes;
using ILWorkFlow.Contracts.WorkflowInstances;
namespace ILWorkFlow.Application.Validator.WorkflowInstances;

/// <summary>The shape of a save, checked before anything is read from the database.</summary>
public sealed class SaveInstanceRequestValidator : AbstractValidator<SaveInstanceRequest>
{
    public SaveInstanceRequestValidator()
    {
        RuleFor(x => x.SaveType).Must(type => type?.ToUpperInvariant() is "DRAFT" or "SUBMIT")
            .OverridePropertyName("save_type").WithMessage("save_type must be DRAFT or SUBMIT.");
        RuleFor(x => x.WorkflowDefinitionId).NotEmpty().When(x => string.IsNullOrEmpty(x.InstanceNumber))
            .OverridePropertyName("workflow_definition_id").WithMessage("A new instance needs workflow_definition_id; later saves send instance_number.");
        RuleFor(x => x.InstanceNumber).MaximumLength(20).OverridePropertyName("instance_number");
        RuleFor(x => x.RowVersion).NotNull().When(x => !string.IsNullOrEmpty(x.InstanceNumber))
            .OverridePropertyName("row_version").WithMessage("row_version is required with instance_number.");
    }
}

/// <summary>
/// A save's data against the instance's attribute configuration: the layout (sections, sub-sections, attribute keys),
/// each key once, and on submit every mandatory attribute filled in (reported under the attribute's key).
/// </summary>
public sealed class InstanceDataValidator : AbstractValidator<IReadOnlyList<InstanceSection>>
{
    public InstanceDataValidator(AttributeConfigurationPayload configuration, bool submit)
    {
        RuleFor(data => data).Custom((data, context) =>
        {
            foreach (var error in InstanceData.LayoutErrors(configuration, data).Distinct()) context.AddFailure(new ValidationFailure("data", error));

            var sent = data.SelectMany(section => (section.Attributes ?? [])
                .Concat((section.SubSection ?? []).SelectMany(sub => sub.Attributes ?? []))).ToList();
            if (sent.Any(a => string.IsNullOrWhiteSpace(a.AttributeKey))) context.AddFailure(new ValidationFailure("data", "Every attribute needs an attribute_key."));
            foreach (var repeated in sent.Where(a => !string.IsNullOrWhiteSpace(a.AttributeKey)).GroupBy(a => a.AttributeKey).Where(g => g.Count() > 1))
                context.AddFailure(new ValidationFailure("data", $"Attribute '{repeated.Key}' is sent more than once."));

            if (!submit) return;
            var values = sent.Where(a => !string.IsNullOrWhiteSpace(a.AttributeKey)).GroupBy(a => a.AttributeKey)
                .ToDictionary(g => g.Key, g => g.First().AttributeValue ?? default);
            foreach (var key in InstanceData.MissingMandatory(InstanceData.Attributes(configuration), values))
                context.AddFailure(new ValidationFailure(key, $"'{key}' is mandatory."));
        });
    }
}

/// <summary>An action against the stage of the task it completes: one of the stage's buttons, with a remark when it requires a reason.</summary>
public sealed class InstanceActionRequestValidator : AbstractValidator<InstanceActionRequest>
{
    public InstanceActionRequestValidator(StageDefinition? stage)
    {
        RuleFor(x => x).Custom((request, context) =>
        {
            if (string.IsNullOrWhiteSpace(request.ActionKey))
            {
                context.AddFailure(new ValidationFailure("action_key", "action_key is required."));
                return;
            }
            var action = Find(stage, request.ActionKey);
            if (action is null) context.AddFailure(new ValidationFailure("action_key", $"Unknown action '{request.ActionKey}' for this stage."));
            else if (action.RequireReason && string.IsNullOrWhiteSpace(request.Remark))
                context.AddFailure(new ValidationFailure("remark", $"{action.DisplayLabel} requires a remark."));
        });
    }

    /// <summary>The stage's button with this key, whatever casing the client sent.</summary>
    public static StageAction? Find(StageDefinition? stage, string actionKey) =>
        stage?.Actions?.FirstOrDefault(a => string.Equals(a.ActionKey, actionKey, StringComparison.OrdinalIgnoreCase));
}

/// <summary>A search: known operators, a value each operator can compare, and a known status.</summary>
public sealed class InstanceSearchRequestValidator : AbstractValidator<InstanceSearchRequest>
{
    public static readonly string[] Operators = ["eq", "gt", "gte", "lt", "lte", "contains"];
    private static readonly string[] Statuses = [InstanceStatus.Draft, InstanceStatus.Open, InstanceStatus.Completed, InstanceStatus.Cancelled];

    public InstanceSearchRequestValidator()
    {
        RuleFor(x => x).Custom((request, context) =>
        {
            foreach (var (filter, i) in (request.Filters ?? []).Select((filter, i) => (filter, i)))
            {
                var op = filter.Operator?.ToLowerInvariant() ?? "";
                if (string.IsNullOrWhiteSpace(filter.AttributeKey)) context.AddFailure(new ValidationFailure($"filters[{i}].attribute_key", "attribute_key is required."));
                if (!Operators.Contains(op))
                    context.AddFailure(new ValidationFailure($"filters[{i}].operator", $"Unknown operator '{filter.Operator}'. Use eq, gt, gte, lt, lte or contains."));
                else if (op == "contains" ? filter.Value.ValueKind != JsonValueKind.String : !Comparable(op, filter.Value))
                    context.AddFailure(new ValidationFailure($"filters[{i}].value",
                        op == "contains" ? "contains needs a string." : $"{op} needs a number, date (yyyy-MM-dd), date-time or time."));
            }
            if (request.Status is { Length: > 0 } status && !Statuses.Contains(status.ToUpperInvariant()))
                context.AddFailure(new ValidationFailure("status", "status must be DRAFT, OPEN, COMPLETED or CANCELLED."));
        });
    }

    // eq compares a number or any text; the range operators a number or a moment (date, date-time or time).
    private static bool Comparable(string op, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => true,
        JsonValueKind.String => op == "eq" || InstanceData.ParseMoment(value.GetString()!) is not (null, null, null),
        _ => false
    };
}
