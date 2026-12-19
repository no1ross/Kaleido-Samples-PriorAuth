# Prior authorization sample

A prior-authorization intake built with [Kaleido](https://github.com/no1ross/Kaleido): a caller identifies a member, says what imaging
service is needed, and the request moves from a generic **Intake** process to the **Radiology**
process that owns it, through the questions Radiology needs, to submission. The same steps serve a
web UI, an AI agent over MCP, and service-to-service calls.

The active .NET 10 backend is the **Direct** implementation: eight `Kaleido.Samples.PriorAuth.Direct.*` host projects under `src/Services/`, grouped as Direct services in the solutions. They reuse the steps, handlers, query sources and data in `src/Common`, publish their own `/registry`, and call version-pinned peer services without a central Registry or router. The original router source is parked for a later, separate Router implementation over the same Common project. The Direct-only compose workflow builds from the adjacent Kaleido source and starts the eight services, EventCollector and Aspire; it does not start the parked router or Angular UI. Package-only builds await a matching Kaleido release. Build Kaleido separately in **Debug**, then use `dotnet build src/Common/Kaleido.Samples.PriorAuth.Common.csproj -p:UseLocalKaleido=true -p:BuildProjectReferences=false` followed by `dotnet build Kaleido.Samples.PriorAuth.CI.slnf -p:UseLocalKaleido=true -p:BuildProjectReferences=false -m:1` for the Direct backend. This uses prebuilt Kaleido outputs without rebuilding its projects; `-m:1` and the Common-first build keep sample dependencies in order. Use the same flags for sample tests. `.Local.slnx` includes Kaleido projects for browsing/debugging, so do not build that full solution when you intend to build only the sample.

This README is a short walkthrough. The conventions and details live in
[`AGENTS.md`](AGENTS.md) (tooling, verification, running, configuration, ports), [`docs/AUTH.md`](docs/AUTH.md) (the auth model), [`docs/DESIGN.md`](docs/DESIGN.md) (history, audit fields and the other conventions) and
[`docs/HANDOFF.md`](docs/HANDOFF.md) (the cross-processor handoff, backend and UI).

| Folder | Holds |
|---|---|
| `src/` | the services (`Services/*`), the router, the EventCollector, the seeder, and `Common` (the steps, handlers, query sources, data and dev auth they share) |
| `ui/` | the Angular app |
| `compose/` | the compose files for running everything in containers |
| `docs/` | design notes (the handoff) |
| `tests/` | tests, when there are any |
| `data/` | the SQLite databases, created at runtime (not committed) |

## What runs

```mermaid
flowchart LR
    intake["Intake :8085"]
    radiology["Radiology :8088"]
    history["History :8089"]
    member["Member :8084"]
    provider["Provider :8083"]
    others["CodeSet :8082<br/>Configuration :8087<br/>ReferenceData :8081"]
    events["EventCollector :8086"]

    intake -- "handoff" --> radiology
    intake --> member
    radiology --> member
    radiology --> provider
    intake -- "records" --> history
    radiology -- "records" --> history
    intake --> others
    radiology --> others
    intake -. "events" .-> events
    radiology -. "events" .-> events
```

| Host | Role |
|---|---|
| Router / UI | Parked for a later phase; neither runs in the Direct backend Compose stack. |
| Intake | The front door process: start, find the member, capture the requested service, hand off to the product process. |
| Radiology | The product process: MRI/CT questions, providers, clinical questions, review, submit. |
| History | One record per request with its latest snapshot; the request list in the UI and the agent's first tool. |
| Member, Provider, CodeSet, Configuration, ReferenceData | Query sources (member search, provider search, procedure codes, questionnaires and routing rules, plans and states). |
| EventCollector | Receives the services' events (redacted PHI) so they can be inspected. |

Each service has its own SQLite database under `data/`; Intake and Radiology also keep Kaleido's
process state, outbox and idempotency records in a `*-process.db`.

## Run it

0. **Pack local Kaleido source.** Check out Kaleido beside this repo (`..\Kaleido`). The checked-in
   preview packages do not yet contain the Direct backend's current API. From the repo root, run
   `./scripts/publish-direct.ps1`: it builds Kaleido in Debug, packs its `.nupkg` and `.snupkg` symbols
   into ignored `artifacts/kaleido-packages/`, records the exact version and runs Kaleido's package
   consumer gate. Compose then restores that exact version from the local feed, builds all nine .NET 10
   apps inside one image build, and places the framework PDBs beside their DLLs for container debugging.
   No package-feed credentials or Kaleido source copy are included in the container build context.
   On a network whose TLS-inspection proxy uses a private CA, copy its **public** PEM root certificate to
   `compose/certs/local-build-ca.crt` before `podman compose ... build referencedata`. This ignored, optional file is trusted in the
   SDK build stage only; ordinary developers need no such file and TLS verification remains enabled.

1. **Seed** the shared reference databases once, and again after reference-data changes, from the repo root:

   ```powershell
   dotnet run --project src/Seeder/Kaleido.Samples.PriorAuth.Seeder.csproj -p:UseLocalKaleido=true -p:BuildProjectReferences=false -- --domains=ReferenceData,CodeSet,Configuration,ProviderSearch,MemberService
   ```

2. **Start the Direct backend** from the repo root with
   `podman compose -f compose/docker-compose.yml build referencedata` followed by
   `podman compose -f compose/docker-compose.yml up --no-build -d` (the eight Direct services and
   EventCollector share one image). `tls-init` creates a local CA and 30-day service certificate in a Podman volume; no private key is
   checked in. The services verify peer certificates and expose HTTPS on ports 8081–8085 and 8087–8089;
   EventCollector is on HTTPS port 8086, and Aspire is on HTTP port 18888. Use
   `podman compose -f compose/docker-compose.yml ps` to inspect readiness. The shared source-based
   build is deliberately larger than a published-package release build. This is a local demonstration,
   not a production identity or certificate setup. For framework debugging, attach a debugger that
   supports Linux .NET containers, load the PDBs alongside `/app/services/<Service>/*.dll`, and map
   the symbol's source path to the local `../Kaleido` checkout if your debugger cannot resolve it.
   The service PDBs are also in each published directory; the browser UI and router remain out of scope.

3. **Test the backend** with the in-process unit and functional suites in `tests/README.md` or call
   a service's `/registry` over HTTPS with a trusted local CA and a dev token. The Direct phase has
   no running router, UI, MCP endpoint or login endpoint; those integrations come later.

The databases are created at startup with `EnsureCreated`, which never changes an existing file:
after an entity change, delete the affected `.db` (see [`AGENTS.md`](AGENTS.md#local-run-workflow)).

## Personas: who can do what

| Persona | Roles | Can |
|---|---|---|
| `alice` | none | use Intake and the searches; is refused at the hand-off to Radiology |
| `bob` | `radiology` | run a request through Intake and Radiology to submission |
| `carol` | `admin`, `radiology` | the same as bob in this sample |

Every host enforces authorization (`ZeroTrust`): each service declares who may use it, and a
capability without a rule is not published at all. The registry is filtered per caller, so alice's
UI and agent never see Radiology's steps. When Intake hands a request to Radiology it calls **on
behalf of** the user (the same name and roles, plus the calling service as the actor), so Radiology
still knows it is bob; some capabilities accept only service-to-service calls. The rules are in
[`docs/AUTH.md`](docs/AUTH.md#auth-model).

## A request, end to end

Signed in as bob, in the UI or through an agent:

| # | Process | Step | What happens |
|---|---|---|---|
| 1 | Intake | Start | A process is created; its id travels on every later call, searches included. |
| 2 | Intake | Validate Member, Capture Member | The member comes from a lookup over the Member search (name, member ID, date of birth); the caller picks the match. |
| 3 | Intake | Capture Requested Service | The procedure code decides the product (Configuration's routing rules): an imaging code hands the request to **Radiology** with the same process id. The response names the target processor; the consumer reads Radiology's state next ([`docs/HANDOFF.md`](docs/HANDOFF.md)). |
| 4 | Radiology | Capture MRI Information, or Confirm CT Instead Of MRI | An **information request**: Radiology asks the questions configured for the service (some only when an earlier answer makes them apply). The UI shows a form; an agent asks the user round by round. |
| 5 | Radiology | Capture Requesting Provider, Capture Servicing Provider | Providers come from searches that only Radiology may call; Radiology publishes them to the caller as views over those internal searches. |
| 6 | Radiology | Capture Clinical Information | Clinical questions, when the service requires them. |
| 7 | Radiology | Review, Submit | A review of everything captured, then an attestation as the last information request. |

After every step that changes what a reviewer would see, the process records its snapshot in
**History** (the step fails if History does not record it). Each row in the Intake, Radiology and History databases also records who created and last changed it,
through which service, and when ([audit fields](docs/DESIGN.md#audit-fields)).
The **History** page lists requests; a request can be resumed from there.

To follow one request across services, filter the Aspire dashboard by its process id or request id:
every hop carries both (correlation headers), and the events the services publish reach the
EventCollector with PHI removed.

## Connect an AI agent

The router's MCP endpoint is `http://localhost:8080/mcp`. It needs a persona's token:
`./scripts/mcp-login.ps1 bob` signs in and stores the token where the
repository's MCP configuration reads it. The agent starts with a short list of tools (the request
list and the entry steps); the next steps, their inputs and the searches they need arrive with each
response as the process moves on.

## More

- [`AGENTS.md`](AGENTS.md): tooling, verification, the local run workflow, configuration per environment, ports
- [`docs/AUTH.md`](docs/AUTH.md): the auth model
- [`docs/DESIGN.md`](docs/DESIGN.md): history recording, audit fields and the sample's other conventions
- [`docs/HANDOFF.md`](docs/HANDOFF.md): the Intake to Radiology handoff, its contract and the UI's handling
- [Kaleido](https://github.com/no1ross/Kaleido) and its [consumer guide](https://github.com/no1ross/Kaleido/blob/master/docs/guide/README.md): Kaleido's concepts with a smaller, tested example
- [MCP adapter](https://github.com/no1ross/Kaleido/blob/master/src/Kaleido.Http.Mcp/README.md): tool listing, information requests over MCP
