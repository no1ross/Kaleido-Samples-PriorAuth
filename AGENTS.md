## Local tooling
- Use `podman`, not `docker`
- When validating compose/container workflows, run `podman compose ...`
- Do not suggest `docker` commands unless explicitly asked
- npx @microsoft/aspire-cli dashboard run - to run Aspire for OTel

## PriorAuth layout
- `compose/` contains local orchestration files
- `ui/` is the Angular frontend; `ui/priorauth-ui.esproj` makes it a Visual Studio project (Start runs `npm start`, so `ng` need not be on PATH). The npm scripts stay the build and test commands; the CI filter leaves the esproj out
- `src/Services/*/` are the ASP.NET Core services (targeting .NET 8); `src/Router/` is the gateway with the MCP adapter, `EventCollector/` receives the services' events, and `Seeder/` seeds the shared databases
- `src/Common/` holds the steps, handlers, query sources, data and dev auth the services share
- `tests/` holds the unit tests (`Kaleido.Samples.PriorAuth.UnitTests`) and the functional tests that run the whole sample in-process (`Kaleido.Samples.PriorAuth.FunctionalTests`)

## Verification
- For backend changes, prefer `dotnet build` on the affected project
- Run the backend tests: `dotnet test Kaleido.Samples.PriorAuth.CI.slnf` (both test projects; CI runs the same). See [`tests/README.md`](tests/README.md)
- A change in a step, handler, query or setting comes with its test: a unit test for its logic, a functional test when it changes what a caller sees across services
- For UI changes, run from `ui/`:
  - `npm test`
  - `npm run build`
- If a change touches UI + backend integration, validate both

## UI dependencies
- `npm audit` in `ui/` is kept at 0 (no1ross/Kaleido#97). Upgrade with versions published at least 7 days earlier (Dependabot's cooldown is 7 days); never `npm audit fix --force`. `npm install --before=<date>` re-resolves without picking a newer transitive release.
- `package.json` `overrides` pin `vite` 7.3.7 and `@modelcontextprotocol/sdk` 1.32.1, the fixed versions that `@angular/build`/`@angular/cli` 21.2.28 depend on. **Remove both overrides when Angular is updated to 21.2.28 or later**: they would otherwise hold back the Vite and MCP SDK versions Angular asks for.
- Security overrides (#20): `undici@6` 6.29.1 and `undici@7` 7.30.1 (`@angular/build` 21.2.28 still pins a vulnerable 7.x; also `jsdom`, `node-gyp`), `fast-uri@3` 3.1.9 (`ajv`), `body-parser@2` 2.4.0 (`express` under the MCP SDK), `minimatch@10` 11.0.2 (GHSA-g3hv-75wg-m249; `@tufjs/models`, `ignore-walk`) and `glob@13` 14.0.3 (GHSA-3g3m-2fjr-6pw4; `@npmcli/package-json`, `cacache`), all under `@angular/cli`; no 10.x/13.x fix exists. Remove each once its dependents ask for the fixed version or later. fast-uri 3.1.9 and body-parser 2.4.0 were taken under 7 days old: a one-time exception for these security fixes, approved by the maintainer.

## Local Kaleido source
- `UseLocalKaleido=true` builds against the Kaleido repository next to this one instead of the packages. `Directory.Build.targets` turns each `Kaleido*` PackageReference into a ProjectReference to `$(KaleidoSourceRoot)<Name>\<Name>.csproj` (default `..\Kaleido\src\`). The consumer analyzers (KAL2xxx), which the `Kaleido` package brings through `Kaleido.Analyzers`, come from `..\Kaleido\tools\analyzers\Kaleido.Analyzers` as an Analyzer reference (`KaleidoAnalyzersProject`). A missing project fails the build with its path.
- Three ways to switch, the last wins: copy `Kaleido.Local.props.example` to the untracked `Kaleido.Local.props` (the default; delete it to go back), the `UseLocalKaleido` environment variable, `-p:UseLocalKaleido=true|false`. After switching, VS needs a restore or reload of the projects.
- `Kaleido.Samples.PriorAuth.Local.slnx` adds the Kaleido projects to the solution for browsing and debugging. Keep its sample projects in step with `Kaleido.Samples.PriorAuth.slnx`.
- CI and containers always use the packages: `.dockerignore` keeps `Kaleido.Local.props` out of the images, and `../Kaleido` is outside their build context.
- Local Kaleido can be ahead of `KaleidoVersion` (`Directory.Packages.props`). A build error then means the sample needs updating for the newer API; it is not caused by the switch.

## Local run workflow
- Prefer the compose file under `compose/` (`docker-compose.yml`; `docker-compose.override.yml` is for local overrides and sets nothing by default): it runs the router and every service as Production. The UI is not in compose and the router neither serves nor proxies it: run it with `npm start` in `ui/` (or Start on the esproj) at `http://localhost:4200` (see [Configuration per environment](#configuration-per-environment))
- For backend-only work, `dotnet run` the affected services instead
- If only the UI is changing, prefer running the Angular dev server directly
- The PriorAuth seeder is now a local-only workflow; it is no longer run as a compose service
- Seed shared databases locally before starting compose-backed services:
  - `dotnet run --project src/Seeder/Kaleido.Samples.PriorAuth.Seeder.csproj -- --domains=ReferenceData,CodeSet,Configuration,ProviderSearch,MemberService`
- Shared SQLite files live under `data/`
- Compose mounts that host directory into service containers as `/app/data`
- Runtime-created DBs like `eventcollector.db`, `intake.db`, `radiology.db`, `history.db` and every service's `{service}-process.db` may appear in `data/` after services start
- The `*-process.db` files are the Kaleido stores (process state, idempotent results, event outbox), one per service: every service writes its events, a query-only one included (no1ross/Kaleido#552). `AddPriorAuthStores("{Service}Process")` (`src/Common/PriorAuthStores.cs`) registers them and a relay on that database that publishes its events to the EventCollector (`HttpEventPublisher`). Interim (#28): one shared database, `AddSqliteStores` (no1ross/Kaleido#558) and one relay host (#31) follow. The router keeps in-memory stores and no relay, so its `/health` is `Degraded` (`kaleido-outbox`) until it leaves Kaleido (#34)
- They are created with `EnsureCreated`, which never adds tables to an existing file: after a store schema change (e.g. the Kaleido master upgrade, #22) delete them; they are recreated at startup
- The services' own databases (`intake.db`, `radiology.db`, `history.db`) are created the same way: after an entity change, delete the affected file (and its `*-process.db`, so no process points at missing data)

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
- UI: the global `kaleido-correlation-interceptor` already sends it on every request while a process is active; member search etc. still work without one before a process exists.
- MCP: the router uses `Kaleido:Mcp:ToolListing = FrontDoor` ([ADR 0016](https://github.com/no1ross/Kaleido/blob/master/docs/decisions/0016-mcp-front-door-tool-listing.md)) with `ListedTools = [history_prior_auth_record_list]`. Its instructions tell the agent to start the intake first and pass that processId on every call, searches included; the adapter sends it as the header and fills a search's own `processId` parameter from it.
- Radiology's steps and the provider searches they need are not on the agent's tool list: they arrive in `next` (inputs, hints, the search with the processId pre-filled) and run with `call_tool`.

## Idempotent execute calls (UI)
- Every step call goes through `ProcessService.executeStep`, which sends it with `IdempotentExecuteService`: a new `Idempotency-Key` per logical call, as the Kaleido .NET clients do ([Kaleido.Http README](https://github.com/no1ross/Kaleido/blob/master/src/Kaleido.Http/README.md), Idempotent execution).
- The UI's own retries send the same key: after `409 pro_idempotency_in_progress` (waiting `Retry-After`, 1 s when unreadable) and after a lost response (status 0, 502, 503, 504); at most 3 attempts.
- An identical call (same URL, process id and body) made while one is in flight reuses its key: a double click runs the step once, and both get its answer.
- `409 pro_idempotency_outcome_unknown` (the service stopped while an earlier attempt ran): the UI reloads the process state and shows a warning; the user decides whether to try again.
- Every service's CORS policy exposes `Retry-After` and `Idempotent-Replayed`, so the UI can read them in `direct` mode (cross-origin).

## The member cannot change once the request is under way
- Radiology's `ValidateMemberStep` / `CaptureMemberStep` exist for a request handed off without a member (service captured first in Intake; `StartRadiologyIntake` then requires Validate Member). They close when the MRI or CT questions are answered (`[AvailableUntil<CaptureMriInfoStep>]`, `[AvailableUntil<ConfirmCtInsteadOfMriStep>]`): the member is settled before those questions in every path.
- After that, Radiology offers only Capture Requested Service, Remove Requested Service and Capture Requesting Provider (which closes the other two). Calling a member step then is refused with `pro_step_not_available`.

## Errors a caller can fix
- Request paths throw `KaleidoValidationException` with the sample's own codes (`src/Common/Compliance/PriorAuthErrorCodes.cs`), never `InvalidOperationException` (a 500 the caller cannot act on) and never Kaleido's `qry_*`/`pro_*` codes. Step handlers reject with a business message instead of throwing.
- Query parameters that a source needs are `[Required]` (nullable for value types, e.g. `Guid? ProcessId`), so Kaleido rejects a missing one with 400 before the source runs.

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

## Counting query results
- Every service whose query sources read an EF Core database (CodeSet, Configuration, History, Member, Provider, ReferenceData, Radiology) calls `AddPriorAuthEfCoreQueries()` (`src/Common/Queryable`): a full page is counted with one `SELECT COUNT(*)` instead of reading every matching row (visible in the EF command log in Aspire). Kaleido's default executor counts an async query by enumerating it ([PATTERNS](https://github.com/no1ross/Kaleido/blob/master/docs/PATTERNS.md), no1ross/Kaleido#352).
- The executor serves every source of the service: a query that is not EF Core's (Radiology's delegated provider searches) uses LINQ.

## What a view returns
- View output records describe every property (`[Description]`): KAL2021 is an error in the samples. The descriptions reach the agent with the data (`fieldDescriptions` in MCP results).

## Sensitive data in events
- Member fields are classified with `[Phi]` (name, display name, date of birth) and `[Pii]` (email, phone, address) from `src/Common/Compliance/PriorAuthDataClassifications.cs`.
- Kaleido redacts classified values in event payloads before the outbox write ([ADR 0013](https://github.com/no1ross/Kaleido/blob/master/docs/decisions/0013-event-payloads-classified-and-redacted.md)); responses to callers keep the real values.
- Every service calls `AddPriorAuthEventRedaction()` (`src/Common/Compliance/PriorAuthEventRedaction.cs`): events keep PII and erase PHI. It is the event policy only (`AddEventRedaction`, ADR 0025); log redaction (`AddRedaction`) would be configured separately. To pseudonymize instead, map a classification to an HMAC or encrypting redactor there.

## Configuration per environment
- **Containers run as Production** (images are built `Release`; compose sets no `ASPNETCORE_ENVIRONMENT`), so they read only each host's `appsettings.json`: container addresses (`http://member:8080`, `http://eventcollector:8080`), `data/...` paths (`/app/data` in the container) and the dashboard's OTLP endpoint `http://aspire-dashboard:18889`. Swagger is Development-only, so it is off in containers.
- **`dotnet run` is Development**: `appsettings.Development.json` overrides those with `localhost` ports, `../../../data/...` paths (`../../data/...` for the EventCollector) and `http://localhost:4317`.
- Do not set `ASPNETCORE_ENVIRONMENT=Development` in compose: the containers would read the `localhost` settings.

## Telemetry
- Each Kaleido service configures its export under `Kaleido:OpenTelemetry` (`Endpoint`, `Protocol`, `ResourceAttributes`); `service.name` is its `Kaleido:ServiceName`. See [the OpenTelemetry provider's README](https://github.com/no1ross/Kaleido/blob/master/src/Kaleido.Observability.OpenTelemetry/README.md).
- Compose sets no `OTEL_*` variables: the configuration applies as written. A standard `OTEL_*` variable, if set, still wins.
- The EventCollector is not a Kaleido service: it wires OpenTelemetry itself from its own `OpenTelemetry` section, with the same precedence.

## Environment assumptions
- Assume `ASPNETCORE_ENVIRONMENT=Development` for `dotnet run` on this machine, and Production in containers
- Use `npm` for the Angular app
- Preserve existing service ports and compose service names unless the task requires changing them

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

This pattern applies uniformly for any cross-processor handoff (Intake → Radiology, Intake → Oncology, etc.). See [`docs/HANDOFF.md`](docs/HANDOFF.md) for a full walkthrough.

## Local ports
- router: `8080`
- referencedata: `8081`
- codeset: `8082`
- provider: `8083`
- member: `8084`
- intake: `8085`
- eventcollector: `8086`
- configuration: `8087`
- radiology: `8088`
- history: `8089`
- aspire dashboard: `18888`
