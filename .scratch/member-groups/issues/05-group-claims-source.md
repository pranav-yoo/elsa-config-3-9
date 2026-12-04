---
labels: [wayfinder:grilling]
status: closed
assignee:
blocked-by: [01-elsa-live-group-candidates]
---
# How does a signed-in user's group membership reach Elsa?

## Question

Elsa reads groups from claims (GroupClaimTypes). Add a groups claim when our tokens are issued / in UserTokenAuthentication (read MemberGroupUsers), or replace IUserTaskIdentityResolver? Trade-off: claims go stale until the token is renewed vs a lookup per request.

> Confirmed by "How do Elsa live group candidates behave end to end?": Elsa Identity tokens carry no group claims, so this
> decision is required. The options are a groups claim when tokens are issued, an ASP.NET IClaimsTransformation, or a
> replacement IUserTaskIdentityResolver.
