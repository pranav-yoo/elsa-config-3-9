using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using FluentValidation;
namespace ILWorkFlow.Application.Common;

/// <summary>A format check plus the sentence that explains it, so every error message for a format reads the same.</summary>
/// <param name="Description">Completes "&lt;field&gt; ...", for example "must be UPPER_CASE letters, digits or '_' (max 40)".</param>
public sealed record ValidationPattern(Regex Regex, string Description)
{
    /// <summary>False for null, so callers need no separate null check.</summary>
    public bool IsMatch([NotNullWhen(true)] string? value) => value is not null && Regex.IsMatch(value);

    /// <summary>"Action key 'x' must be UPPER_CASE ...", the message for a value that does not match.</summary>
    public string Error(string field) => $"{field} {Description}.";
}

/// <summary>
/// Every identifier format the API accepts, in one place. Add a new format here, then use it from any validator:
/// <c>RuleFor(x => x.Id).Matches(ValidationPatterns.DefinitionId, "workflow_definition_id")</c> or
/// <c>ValidationPatterns.StageKey.IsMatch(key)</c> inside a custom rule.
/// The regexes are source-generated (compiled at build time, no runtime Regex construction).
/// </summary>
public static partial class ValidationPatterns
{
    public static readonly ValidationPattern StageKey =
        new(StageKeyRegex(), "must start with a letter and use letters, digits or '_' (max 64)");

    public static readonly ValidationPattern ActionKey =
        new(ActionKeyRegex(), "must be UPPER_CASE letters, digits or '_' (max 40)");

    public static readonly ValidationPattern DefinitionId =
        new(DefinitionIdRegex(), "must start with a letter or digit and use only letters, digits, '_' or '-' (max 128 characters)");

    /// <summary>FluentValidation rule: the value must match <paramref name="pattern"/>; the message names <paramref name="field"/>.</summary>
    public static IRuleBuilderOptions<T, string?> Matches<T>(this IRuleBuilder<T, string?> rule, ValidationPattern pattern, string field) =>
        rule.Must(pattern.IsMatch).WithMessage(pattern.Error(field));

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,63}$")]
    private static partial Regex StageKeyRegex();

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,39}$")]
    private static partial Regex ActionKeyRegex();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]{0,127}$")]
    private static partial Regex DefinitionIdRegex();
}
