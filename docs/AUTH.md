# Auth model

How the sample authenticates and authorizes: the dev tokens standing in for an identity provider, the policies, the personas. Moved from `AGENTS.md`, which links here.

## Auth model

The sample's dev auth (`src/Common/Auth`) stands in for a real IdP. Kaleido itself only reads `ClaimTypes.Role` and evaluates policies.

- **Every host sets `AddKaleido(…, o => o.AuthorizationMode = KaleidoAuthorizationMode.ZeroTrust)`**, router included. Each leaf defines `DefaultAuthorization` (an explicit service rule), overridden by a capability's `[KaleidoAuthorization]`. A capability with neither is omitted from discovery and endpoint mapping, and denied by generic execution. The router filters the aggregate by the leaf's effective rules.
  - Intake, Member, CodeSet, ReferenceData, History: `Policy = DevAuthPolicies.AuthenticatedUser` (any logged-in caller).
  - Provider, Configuration: `Policy = DevAuthPolicies.InternalCaller` (service-to-service only).
  - Radiology: `Roles = "radiology"`.
  - Exceptions: `StartRadiologyIntakeStep` needs `radiology` **and** `OnBehalfOfUser`; `GenerateSnapshotStep`, `UpsertPriorAuthRecordStep`, and ReferenceData `PlanQueryContextSource` need `InternalCaller`.
- **Roles describe the user; the actor claim describes the call; the principal type says whether a user is behind it.** No user ever gets an `internal` or `intake` role. Every token carries `kaleido_principal` (`user` or `service`), signed into it.
  - Direct user call: name + the user's roles, `kaleido_principal = user`.
  - On-behalf-of hop (`DevTokenExchangeHandler`, added with `AddKaleidoClientHandler<T>()` on hosts with `Kaleido:OnBehalfOfCalls = Exchange`, [ADR 0038](https://github.com/no1ross/Kaleido/blob/master/docs/decisions/0038-the-authentication-model.md)): a new dev token with the same name + roles, plus `act = {calling service}` (the standard actor claim; Kaleido records it as the caller's actor on events and spans), `kaleido_principal = user`.
  - Pure service token (`IssueServiceToken`, used by the router's registry clients and by outbound calls with no inbound user): `svc-{service}`, service app roles (`radiology, admin`), plus the actor claim, `kaleido_principal = service`.
- **`InternalCaller` policy** = actor claim present. Use `Policy = DevAuthPolicies.InternalCaller` for capabilities that must never be called directly by a consumer; a service acting on its own passes it.
- **`OnBehalfOfUser` policy** = actor claim present **and** `kaleido_principal = user`. Use it for a handoff that must carry a real user: combine it with `Roles` for the user's role (`StartRadiologyIntakeStep` = `radiology` + `OnBehalfOfUser`). A pure service token never passes it, even though its app roles include `radiology`, so the router's aggregate (fetched with its service token) does not list that step; no consumer could call it directly anyway.
- **Personas** (router `/auth/login`):
  - `alice`: no domain role. Can use Intake, but is refused at the Radiology handoff.
  - `bob`: `radiology`.
  - `carol`: `admin, radiology`.
- The router (MCP) uses the same handler with `Kaleido:OnBehalfOfCalls = Exchange` (`AddMcp()` requires it: the agent's token is never passed through) and `DevAuth:ExchangeActsAs = User`: a tool call carries a new dev token for the user that names no actor (an actor would satisfy `InternalCaller`), and its registry fetches keep the router's service token. Anonymous callers stay anonymous on every hop: Kaleido's guard sends nothing for them, whatever a handler sets.
