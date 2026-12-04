# Tests

```powershell
dotnet test --solution Kaleido.Samples.PriorAuth.CI.slnf --no-build
```

runs both projects, as CI does (`.github/workflows/build.yml`). In local-source mode, build Kaleido separately in Debug, build this sample's Common project, then build the sample CI filter with `-p:UseLocalKaleido=true -p:BuildProjectReferences=false -m:1`; test it with `dotnet test --solution Kaleido.Samples.PriorAuth.CI.slnf -p:UseLocalKaleido=true -p:BuildProjectReferences=false --no-build` (do not pass `-m:1` to MTP). Neither command rebuilds Kaleido. `Kaleido.Samples.PriorAuth.Local.slnx` is for browsing, not the sample-only build. They also run from Visual Studio's Test Explorer. Nothing needs to be running and nothing is read from `data/`: the functional tests seed
their own databases. The UI's tests live with the app (`ui/src/**/*.spec.ts`, `npm test` in `ui/`).

The tests use plain xUnit (v3) and Moq, with no coverage measurement.

| Project | Tests | How |
|---|---|---|
| `Kaleido.Samples.PriorAuth.UnitTests` | one class at a time: step handlers, services, translation of configured questionnaires, dev auth, the audit interceptor | the other services' answers are canned (`TestSupport/FakeKaleido`), databases are in-memory SQLite (`TestSupport/SqliteDatabase`) |
| `Kaleido.Samples.PriorAuth.FunctionalTests` | the sample as a caller sees it: a request from Intake through Radiology to submission, History, the queries, authorization, events and service-local registries | the whole sample in-process (below) |

## The functional tests' hosts

`Hosting/PriorAuthHosts` (an assembly fixture, started once per run):

1. seeds the reference databases into a new temp folder with the seeder's own seeders;
2. starts the Direct service hosts and EventCollector with `WebApplicationFactory`, in Development,
   on its usual port, with its databases in that folder;
3. routes every outgoing HTTP call to the in-process host on the request's port (`HostRouter`), so
   the hosts call each other as they do under `dotnet run`, credentials included. Only `localhost`
   is accepted: a container address in a Development setting fails the test.

`SampleClient` calls the services as the UI does in direct mode (one persona, the process id on every
call), and `PriorAuthFlow` takes a request's steps. Each test starts its own request, so tests do not
depend on each other.
