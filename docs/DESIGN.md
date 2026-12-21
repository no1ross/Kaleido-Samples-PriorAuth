# How the sample works

The sample's behaviour and conventions, one section per topic. Moved from `AGENTS.md`, which links here; read the section before changing the code it describes.

## History records
- History is the source of truth for finding requests: one record per process (keyed by `ProcessId`) holding the latest snapshot. `PriorAuthorizationId` is set only by the product processor (Radiology); it is empty while the request is in Intake.
- Every Intake/Radiology step that changes what History shows calls its `HistoryClient.RecordAsync(processId)`, which sends the full current snapshot read from the service's own database. The recording processor is the calling processor Kaleido stamps on the call, not a payload field.
- Recording is a hard stop: the step runs in `HistoryRecording.InTransactionAsync`, which commits the service's changes only when the step succeeds. If History does not record (HTTP failure, or an outcome other than completed; logged at Error), the step is rolled back and rejected with `HISTORY_NOT_RECORDED`.
- This is the sample's choice. A production system would feed History from Kaleido's process events (outbox, at-least-once) instead of synchronous calls.

## Audit fields
- Every row of the services' own databases (Intake, Radiology, History; `IAuditable` in `src/Common/Audit`) records `CreatedBy`/`CreatedVia`/`CreatedUtc` and `UpdatedBy`/`UpdatedVia`/`UpdatedUtc`. Handlers never set them: `AuditSaveChangesInterceptor` stamps them on every save (`AddPriorAuthAuditing()` + `UseAuditing(services)` on the context).
- **By** is the caller Kaleido read from the token (`Caller.Name`, else `Caller.Id`): the user on their own call and on an on-behalf-of hop, `svc-{service}` on a service's own call, `system` without a caller. **Via** is the application that made the hop (`CallerActor`, the token's actor claim): e.g. `intake` when Intake hands bob's request to Radiology, `radiology` when Radiology records History for him; empty on a direct user call.
- An added row gets equal Created and Updated values; a changed row gets new Updated values and keeps its Created values. A save that changes nothing (History recording the same snapshot again) leaves `UpdatedUtc` as it was.
- History's list sorts by `UpdatedUtc` (it replaced `LastUpdatedUtc`).
- After pulling this change, the existing `intake.db`, `radiology.db` and `history.db` lack the columns (`EnsureCreated` never alters a file): delete them and their `*-process.db` (see Local run workflow); they are recreated at startup.

## Process id on every call (MCP and UI)
- A request's queries are tracked with its process: every query of a request must carry its process id (`X-Kaleido-Process-Id`).
- UI: `Kaleido-Client-JS` sends it on active Process steps, Process state reads and process-scoped queries. Before a process exists, searches can run without one. The browser's Angular HTTP interceptors do not apply to the shared client's native `fetch` calls.
- MCP: the router uses `Kaleido:Mcp:ToolListing = FrontDoor` ([ADR 0016](https://github.com/no1ross/Kaleido/blob/master/docs/decisions/0016-mcp-front-door-tool-listing.md)) with `ListedTools = [history_prior_auth_record_list]`. Its instructions tell the agent to start the intake first and pass that processId on every call, searches included; the adapter sends it as the header and fills a search's own `processId` parameter from it.
- Radiology's steps and the provider searches they need are not on the agent's tool list: they arrive in `next` (inputs, hints, the search with the processId pre-filled) and run with `call_tool`.

## Idempotent execute calls (UI)
- The active UI sends steps through `ProcessCoordinator.execute` and `Kaleido-Client-JS`'s `process.executeStep`. The client generates one `Idempotency-Key` per invocation and reuses it for that call's transport retries; `ProcessCoordinator.pending` prevents a double click from launching a second invocation.
- The client retries only safe transient failures and `409 pro_idempotency_in_progress` with `Retry-After`; keyed Process POSTs keep their body, request ID and idempotency key across retries (two retries by default). It does not retry `503 pro_outcome_pending_recovery` or ordinary conflicts.
- On `409 pro_idempotency_outcome_unknown`, the coordinator reloads process state before the user decides whether to try again.
- Every Direct service's CORS policy exposes `Retry-After`, `Idempotent-Replayed`, `ETag`, `X-Kaleido-Request-Id` and `X-Kaleido-Process-Id`: the browser reads retry/correlation headers and conditionally revalidates the caller-filtered local Registry using `If-None-Match` (`Cache-Control: private, no-cache`). `AddPriorAuthBrowserCors()` centralizes the current package-backed sample's policy and header list until a Kaleido package containing the `CorsExposedHeadersPolicyName` integration (#682) is available; the host still calls `UseCors("AllowAll")`. The JS client generates a request ID for each logical call, sends it on Registry resolution and capability execution, and logs the echoed server ID for UI-to-service tracing.

## The member cannot change once the request is under way
- Radiology's `ValidateMemberStep` / `CaptureMemberStep` exist for a request handed off without a member (service captured first in Intake; `StartRadiologyIntake` then requires Validate Member). They close when the MRI or CT questions are answered (`[AvailableUntil<CaptureMriInfoStep>]`, `[AvailableUntil<ConfirmCtInsteadOfMriStep>]`): the member is settled before those questions in every path.
- After that, Radiology offers only Capture Requested Service, Remove Requested Service and Capture Requesting Provider (which closes the other two). Calling a member step then is refused with `pro_step_not_available`.

## Conditional questions
- Configured questionnaire items carry `EnableWhen` (binding key, operator, answer). `QuestionnaireTranslation` maps them onto the information request (binding key -> item id; operator names or FHIR symbols). An unknown operator makes Kaleido reject the request as not well-formed (`pro_information_request_invalid`) instead of asking the question always.
- Kaleido decides which questions apply ([ADR 0024](https://github.com/no1ross/Kaleido/blob/master/docs/decisions/0024-conditional-questions.md)). The MCP adapter asks them round by round, and the UI (`information-conditions.ts`) shows a question once it applies and never sends the answers of the others.
- A handler gets no answer for a question that did not apply. `CaptureMriInfoHandler` reads a missing Laterality (BodyPart Spine) as `Laterality.None`.

## Out-of-network facilities
- When the servicing facility chosen in Capture Servicing Provider is out of network, Radiology requires `CaptureOutOfNetworkInfoStep` with the questionnaire configured for that step (Seeder `questionnaire-definitions.json`, `priorauth-out-of-network`: the reason, a description when the reason is Other, and that the member was told about possible costs), then the clinical questions. An in-network facility goes straight to the clinical questions; with no questionnaire configured, none are asked.
- The answers are kept like every configured questionnaire's and show in Review. Whatever they are, the request goes on to review: the reviewer decides (#12).
- History records the facility's network status (`ServicingProviderInNetwork`: null until a facility is chosen); the UI's History list shows it.
- While the questions are pending only they run (a required step), so the facility cannot be changed until they are answered.
- After pulling this change: delete `history.db` (new column, `EnsureCreated`), and run the seeder for `Configuration` (the new questionnaire).

## Cross-processor handoff convention

When a step handler resolves a downstream processor (e.g. Intake routing to Radiology), it:
1. Calls the downstream processor's entry step through the Kaleido process client (`ExecuteStepAsync`, i.e. `POST /{processor}/processes/steps/{step}`) with a typed payload built for it (e.g. `StartRadiologyIntakeStep`) and the same `ProcessId`; it does not forward the original request
2. Returns `ProcessStepHandlerResult.HandOff(targetProcessorName: "radiology")` — leaving `RequiredStep` null

The handler itself returns no typed response — the downstream processor is the source of truth for its own state.

**Backend contract**: When a cross-processor handoff occurs, `StepExecutionResponse` (and `ProcessStateResponse`) will have:
- `TargetProcessorName` set to the name of the target processor (e.g. `"radiology"`)
- `RequiredStep` = null — it is intentionally absent; only the target processor knows its own required step

**Consumer pattern**: When `StepExecutionResponse.TargetProcessorName` is set, call `GET /{targetProcessorName}/processes/{processId}` on the **target processor** to obtain authoritative state. That response will contain:
- `RequiredStep` — the next step to execute on the target processor (an object; for an information step it carries the pending `informationRequest`, e.g. the MRI questions)
- `AvailableSteps` — other steps currently available on the target processor

**UI pattern** (priorauth-ui): `ProcessService.executeStep()` handles this automatically. When `targetProcessorName` is present in the response, it fetches the target processor's state, updates `currentProcessorName` in `ProcessState`, and navigates to the required step — all transparently to call sites. Subsequent `executeStep()` calls will automatically route to the new processor.

This pattern applies uniformly for any cross-processor handoff (Intake → Radiology, Intake → Oncology, etc.). See [`HANDOFF.md`](HANDOFF.md) for a full walkthrough.

## Counting query results
- Every service whose query sources read an EF Core database (CodeSet, Configuration, History, Member, Provider, ReferenceData, Radiology) calls `AddPriorAuthEfCoreQueries()` (`src/Common/Queryable`): a full page is counted with one `SELECT COUNT(*)` instead of reading every matching row (visible in the EF command log in Aspire). Kaleido's default executor counts an async query by enumerating it ([PATTERNS](https://github.com/no1ross/Kaleido/blob/master/docs/PATTERNS.md), no1ross/Kaleido#352).
- The executor serves every source of the service: a query that is not EF Core's (Radiology's delegated provider searches) uses LINQ.

## Sensitive data in events
- Member fields are classified with `[Phi]` (name, display name, date of birth) and `[Pii]` (email, phone, address) from `src/Common/Compliance/PriorAuthDataClassifications.cs`.
- Kaleido redacts classified values in event payloads before the outbox write ([ADR 0013](https://github.com/no1ross/Kaleido/blob/master/docs/decisions/0013-event-payloads-classified-and-redacted.md)); responses to callers keep the real values.
- Every service calls `AddPriorAuthEventRedaction()` (`src/Common/Compliance/PriorAuthEventRedaction.cs`): events keep PII and erase PHI. It is the event policy only (`AddEventRedaction`, ADR 0025); log redaction (`AddRedaction`) would be configured separately. To pseudonymize instead, map a classification to an HMAC or encrypting redactor there.
