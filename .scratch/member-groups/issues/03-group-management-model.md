---
labels: [wayfinder:grilling]
status: closed
assignee:
blocked-by: []
---
# What are member groups and who manages them?

## Question

Shape of our only truly custom part: MemberGroups(Key, Name, TenantId) + MemberGroupUsers(GroupKey, UserId) in the Application schema, members are Elsa users (IUserStore). Who may create groups and change membership (configurator? a new permission?), what the /api/groups surface is, and what happens to configurations that name a deleted group.
