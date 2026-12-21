## Local tooling
- Use `podman`, not `docker`
- When validating compose/container workflows, run `podman compose ...`
- Do not suggest `docker` commands unless explicitly asked
- npx @microsoft/aspire-cli dashboard run - to run Aspire for OTel

## PriorAuth layout
- `compose/` contains local orchestration files
- `ui/` is the Angular frontend; `ui/priorauth-ui.esproj` makes it a Visual Studio project (Start runs `npm start`, so `ng` need not be on PATH). The npm scripts stay the build and test commands; the CI filter leaves the esproj out
- The active .NET 10 Direct ASP.NET Core hosts are `src/Services/*/Kaleido.Samples.PriorAuth.Direct.*.csproj` (grouped under Direct/Services in the solutions); the old host csprojs and `src/Router/` are parked for later router-based work. `EventCollector/` receives the services' events, and `Seeder/` seeds the shared databases
- `src/Common/` holds the steps, handlers, query sources, data and provider-neutral OIDC auth the Direct services share (dev tokens are confined to the parked router and test fixture)
- `tests/` holds the unit tests (`Kaleido.Samples.PriorAuth.UnitTests`) and the functional tests that run the whole sample in-process (`Kaleido.Samples.PriorAuth.FunctionalTests`)

## Verification
- For backend changes, prefer `dotnet build` on the affected project
- Run backend tests with MTP: `dotnet test --solution Kaleido.Samples.PriorAuth.CI.slnf --no-build` (both projects; CI runs the same). In local-source mode, prebuild Kaleido and Common in Debug, build the sample filter with `-p:UseLocalKaleido=true -p:BuildProjectReferences=false -m:1`, then test with `-p:UseLocalKaleido=true -p:BuildProjectReferences=false --no-build` (no `-m:1` for MTP). See [`tests/README.md`](tests/README.md)
- A change in a step, handler, query or setting comes with its test: a unit test for its logic, a functional test when it changes what a caller sees across services
- For UI changes, run from `ui/`:
  - `npm test`
  - `npm run build`
- If a change touches UI + backend integration, validate both
- Before committing, from the repository root (CI runs the same, as Kaleido's build does):
  - `python3 tools/docs/check-text-encoding.py`: every tracked text file is UTF-8, without mojibake
  - `python3 tools/docs/check-agents-size.py`: every `AGENTS.md` stays under 16,000 bytes, so agent tooling loads it whole; move detail into `docs/` and link to it
  - `dotnet format whitespace --folder --include src/ tests/ --exclude '**/obj/**' '**/bin/**' --verify-no-changes` (drop `--verify-no-changes` to fix)

## UI dependencies
- `npm audit` in `ui/` is kept at 0 (no1ross/Kaleido#97). Upgrade with versions published at least 7 days earlier (Dependabot's cooldown is 7 days); never `npm audit fix --force`. `npm install --before=<date>` re-resolves without picking a newer transitive release.
- Angular build/CLI 22.3.1 and core 22.3.3 are pinned to releases at least seven days old; the old Vite and MCP SDK overrides were removed once the CLI supplied fixed versions. Angular 22 needs Node 22.22.3+, 24.15.0+ or 26+. On this machine the system Node 24.13.1 is too old; use `npx --yes --package=node@24.15.0 -c "npm run build"` (or update Node normally) and the same wrapper for `npm test`.
- When iterating on sibling `Kaleido-Client-JS`, build the client and restart the Angular dev server with `npm start -- --prebundle=false` so Vite does not serve a stale prebundled library; use the supported Node wrapper above on this machine.
- Procedure lookup is a two-character typeahead using Registry-described lookup/display fields and a Queryable; selection fills the code, then Continue submits it. Never infer MRI/CT from search text or hardcode procedure code ranges or answer values in Angular: the backend Process response chooses the next step and its configured questions. The Direct-mode fallback lookup map is a sample limitation, not a source of option values.
- Security overrides (#20): `undici@6` 6.29.1 and `undici@7` 7.30.1 (`@angular/build` 21.2.28 still pins a vulnerable 7.x; also `jsdom`, `node-gyp`), `fast-uri@3` 3.1.9 (`ajv`), `body-parser@2` 2.4.0 (`express` under the MCP SDK), `minimatch@10` 11.0.8 (`@tufjs/models`, `ignore-walk`) and `glob@13` 14.0.6 (`@npmcli/package-json`, `cacache`), all under `@angular/cli`; no 10.x/13.x fix exists. Remove each once its dependents ask for the fixed version or later. fast-uri 3.1.9 and body-parser 2.4.0 were taken under 7 days old: a one-time exception for these security fixes, approved by the maintainer.

## Local Kaleido source
- `UseLocalKaleido=true` references the Kaleido repository next to this one instead of packages. `Directory.Build.targets` maps each `Kaleido*` PackageReference to its moved project path under `$(KaleidoSourceRoot)` (default `..\Kaleido\src\`), and references the prebuilt consumer analyzer at `..\Kaleido\tools\analyzers\Kaleido.Analyzers`. A missing mapped project fails the build with its path. Build Kaleido separately in Debug; build this sample with `-p:UseLocalKaleido=true -p:BuildProjectReferences=false` to use its prebuilt outputs without building Kaleido. Build Common first, then the sample-only `Kaleido.Samples.PriorAuth.CI.slnf` with `-m:1` to build sample dependencies in order.
- Three ways to switch, the last wins: copy `Kaleido.Local.props.example` to the untracked `Kaleido.Local.props` (the default; delete it to go back), the `UseLocalKaleido` environment variable, `-p:UseLocalKaleido=true|false`. After switching, VS needs a restore or reload of the projects.
- `Kaleido.Samples.PriorAuth.Local.slnx` includes Kaleido projects for browsing/debugging, not as a sample-only build entry point: building that full solution also builds the listed Kaleido projects. Use `Kaleido.Samples.PriorAuth.CI.slnf` with the no-reference-build flag for sample builds. Keep its sample projects in step with `Kaleido.Samples.PriorAuth.slnx`.
- CI and containers always use the packages: `.dockerignore` keeps `Kaleido.Local.props` out of the images, and `../Kaleido` is outside their build context.
- Local Kaleido can be ahead of `KaleidoVersion` (`Directory.Packages.props`). A build error then means the sample needs updating for the newer API; it is not caused by the switch.

## Local run workflow
- The Direct-only compose file under `compose/` (`docker-compose.yml`; empty local override) runs eight hosts, EventCollector, local Keycloak and Aspire; no router or UI in compose. Set the local secret environment variables listed in `docs/AUTH.md` before using compose. Build and pack the local Kaleido feed (including .snupkg symbols) with `./scripts/publish-direct.ps1`, then `podman compose -f compose/docker-compose.yml build referencedata`, `podman compose -f compose/docker-compose.yml up -d keycloak` (wait for realm discovery), and `podman compose -f compose/docker-compose.yml up --no-build -d intake` from the repo root; start `aspire-dashboard` separately when needed, as the local Podman VM has only 2 GiB; the shared container image builds Direct apps from that feed. It creates local TLS material in a Podman volume.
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

## Errors a caller can fix
- Request paths throw `KaleidoValidationException` with the sample's own codes (`src/Common/Compliance/PriorAuthErrorCodes.cs`), never `InvalidOperationException` (a 500 the caller cannot act on) and never Kaleido's `qry_*`/`pro_*` codes. Step handlers reject with a business message instead of throwing.
- Query parameters that a source needs are `[Required]` (nullable for value types, e.g. `Guid? ProcessId`), so Kaleido rejects a missing one with 400 before the source runs.

## What a view returns
- View output records describe every property (`[Description]`): KAL2021 is an error in the samples. The descriptions reach the agent with the data (`fieldDescriptions` in MCP results).

## Configuration per environment
- **Containers run as Production** (the local-feed image is built `Debug` for symbols; compose sets no `ASPNETCORE_ENVIRONMENT`), so they read each host's `appsettings.json`: HTTPS container addresses (`https://member:8080`, `https://eventcollector:8080`), `data/...` paths (`/app/data` in the container) and the dashboard's HTTP/protobuf OTLP endpoint `http://aspire-dashboard:18890`. Swagger is Development-only, so it is off in containers.
- **`dotnet run` is Development**: `appsettings.Development.json` overrides those with HTTPS localhost ports, `../../../data/...` paths (`../../data/...` for the EventCollector) and `http://localhost:4318` (OTLP HTTP/protobuf).
- Do not set `ASPNETCORE_ENVIRONMENT=Development` in compose: the containers would read the `localhost` settings.

## Telemetry
- Each Kaleido service configures its export under `Kaleido:OpenTelemetry` (`Endpoint`, `Protocol`, `ResourceAttributes`); `service.name` is its `Kaleido:ServiceName`. See [the OpenTelemetry provider's README](https://github.com/no1ross/Kaleido/blob/master/src/Kaleido.Observability.OpenTelemetry/README.md).
- Compose sets no `OTEL_*` variables: the configuration applies as written. A standard `OTEL_*` variable, if set, still wins.
- The EventCollector is not a Kaleido service: it wires OpenTelemetry itself from its own `OpenTelemetry` section, with the same precedence.

## Environment assumptions
- Assume `ASPNETCORE_ENVIRONMENT=Development` for `dotnet run` on this machine, and Production in containers
- Use `npm` for the Angular app
- Preserve existing service ports and compose service names unless the task requires changing them

## Where the sample's design is described

Read the section before changing the code it describes:

- [`docs/AUTH.md`](docs/AUTH.md): the active OIDC auth model, local Keycloak realm, policies and token exchange on outgoing calls.
- [`docs/DESIGN.md`: History records](docs/DESIGN.md#history-records)
- [`docs/DESIGN.md`: Audit fields](docs/DESIGN.md#audit-fields)
- [`docs/DESIGN.md`: Process id on every call (MCP and UI)](docs/DESIGN.md#process-id-on-every-call-mcp-and-ui)
- [`docs/DESIGN.md`: Idempotent execute calls (UI)](docs/DESIGN.md#idempotent-execute-calls-ui)
- [`docs/DESIGN.md`: The member cannot change once the request is under way](docs/DESIGN.md#the-member-cannot-change-once-the-request-is-under-way)
- [`docs/DESIGN.md`: Conditional questions](docs/DESIGN.md#conditional-questions)
- [`docs/DESIGN.md`: Out-of-network facilities](docs/DESIGN.md#out-of-network-facilities)
- [`docs/DESIGN.md`: Cross-processor handoff convention](docs/DESIGN.md#cross-processor-handoff-convention)
- [`docs/DESIGN.md`: Counting query results](docs/DESIGN.md#counting-query-results)
- [`docs/DESIGN.md`: Sensitive data in events](docs/DESIGN.md#sensitive-data-in-events)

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
