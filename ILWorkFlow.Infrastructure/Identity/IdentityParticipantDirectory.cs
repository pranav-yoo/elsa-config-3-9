using Microsoft.EntityFrameworkCore;
using Elsa.Identity.Contracts;
using Elsa.Identity.Models;
using Elsa.UserTasks.Contracts;
using Elsa.UserTasks.Models;
using Elsa.UserTasks.Services;
using ILWorkFlow.Infrastructure.Persistence;

namespace ILWorkFlow.Infrastructure.Identity;

/// <summary>
/// Gives User Tasks the display names of users (our il_workflow.users, else the Elsa user name) and of our member groups. Elsa's default directory knows
/// no one, so tasks would show only IDs. Search and group expansion keep Elsa's empty default: tasks use Live groups,
/// and Elsa expands groups only in Snapshot mode.
/// </summary>
public sealed class IdentityParticipantDirectory(IUserProvider users, WorkFlowDbContext db) : IUserTaskParticipantDirectory
{
    private static readonly EmptyUserTaskParticipantDirectory Empty = new();

    public async Task<IReadOnlyCollection<ParticipantReference>> ResolveDisplayNamesAsync(IReadOnlyCollection<ParticipantReference> participants, CancellationToken cancellationToken)
    {
        var resolved = new List<ParticipantReference>(participants.Count);
        foreach (var participant in participants)
            resolved.Add(string.IsNullOrEmpty(participant.DisplayName) ? participant with { DisplayName = await NameAsync(participant, cancellationToken) } : participant);
        return resolved;
    }

    private async Task<string?> NameAsync(ParticipantReference participant, CancellationToken ct) => participant.Type == UserTaskParticipantType.Group
        ? await db.MemberGroups.IgnoreQueryFilters().Where(group => group.Id == participant.Id).Select(group => group.Name).FirstOrDefaultAsync(ct) // deleted groups keep their name on old tasks
        : await db.Users.Where(user => user.UserId == participant.Id).Select(user => user.Name).FirstOrDefaultAsync(ct) // deleted users keep theirs
          ?? (await users.FindAsync(new UserFilter { Id = participant.Id }, ct))?.Name; // no employee details: the Elsa name (the email)

    public Task<ParticipantSearchResult> SearchAsync(UserTaskParticipantQuery query, CancellationToken cancellationToken) =>
        Empty.SearchAsync(query, cancellationToken);

    public Task<IReadOnlyCollection<ParticipantReference>> EnumerateGroupMembersAsync(ParticipantReference group, CancellationToken cancellationToken) =>
        Empty.EnumerateGroupMembersAsync(group, cancellationToken);
}
