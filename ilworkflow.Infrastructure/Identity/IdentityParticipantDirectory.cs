using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using Elsa.UserTasks.Services;

namespace IlWorkflow.Infrastructure.Identity;

/// <summary>
/// Gives User Tasks the display names of Elsa Identity users. Elsa's default directory knows no one, so candidates and
/// auto-assigned owners were stored without a name; only a claim filled one in (from the claimer's login token).
/// Search and group expansion keep Elsa's empty default: this app has no participant picker and no groups.
/// </summary>
public sealed class IdentityParticipantDirectory(IUserProvider users) : IUserTaskParticipantDirectory
{
    private static readonly EmptyUserTaskParticipantDirectory Empty = new();

    public async Task<IReadOnlyCollection<ParticipantReference>> ResolveDisplayNamesAsync(IReadOnlyCollection<ParticipantReference> participants, CancellationToken cancellationToken)
    {
        var resolved = new List<ParticipantReference>(participants.Count);
        foreach (var participant in participants)
        {
            if (participant.Type != UserTaskParticipantType.User || !string.IsNullOrEmpty(participant.DisplayName))
            {
                resolved.Add(participant);
                continue;
            }
            var user = await users.FindAsync(new UserFilter { Id = participant.Id }, cancellationToken);
            resolved.Add(user is null ? participant : participant with { DisplayName = user.Name });
        }
        return resolved;
    }

    public Task<ParticipantSearchResult> SearchAsync(UserTaskParticipantQuery query, CancellationToken cancellationToken) =>
        Empty.SearchAsync(query, cancellationToken);

    public Task<IReadOnlyCollection<ParticipantReference>> EnumerateGroupMembersAsync(ParticipantReference group, CancellationToken cancellationToken) =>
        Empty.EnumerateGroupMembersAsync(group, cancellationToken);
}
