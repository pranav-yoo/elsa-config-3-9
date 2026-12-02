---
labels: [wayfinder:grilling]
status: open
assignee:
blocked-by: [01-elsa-live-group-candidates]
---
# How does a signed-in user's group membership reach Elsa?

## Question

Elsa reads groups from claims (GroupClaimTypes). Add a groups claim when our tokens are issued / in UserTokenAuthentication (read MemberGroupUsers), or replace IUserTaskIdentityResolver? Trade-off: claims go stale until the token is renewed vs a lookup per request.
