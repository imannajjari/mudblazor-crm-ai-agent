# CLAUDE.md — MudBlazorCrmApp

All code review rules and engineering standards for this repository live in [`GEMINI.md`](GEMINI.md) and [`.agents/skills/code-review-protocol/SKILL.md`](.agents/skills/code-review-protocol/SKILL.md). Read them before working here.

## What this project is

**A demo project.** It is a CRM (derived from the open-source `donpotts/MudBlazorCrmApp` template) chosen as the host application on which an **in-app AI UI agent** is built and demonstrated. The agent works the UI like a person (reads screens, navigates, fills forms, saves with permission), reads data through a read-only catalog, answers how-to questions from the product help, and keeps chat history per user.

The agent design comes from a separate, read-only blueprint (the `AI Agent` documentation repository, kept outside this repository). Do not modify the blueprint from here.

### Demo scope — deliberately not production-hardened

These are accepted for the demo; do not "fix" them unless the user asks:
- Open self-registration (`/identity/register`) and flat authorization: every `[Authorize]` controller gives any signed-in user full CRUD/OData on all entities.
- CORS allows any origin; attachments are served from `wwwroot/upload/files`.
- In-memory agent rate limiter, daily quota and help session store (reset on restart, single instance only).
- SQLite single-file database.

Before any real deployment these must be reviewed (registration, roles/ownership, CORS, upload allow-list, shared state for the agent limiters).

## Solution layout

| Project | Role |
|---|---|
| `MudBlazorCrmApp` | ASP.NET Core host: controllers (OData + REST), EF Core/SQLite, Identity, migrations, seed data, **server side of the agent** (`Services/Agent`, `Controllers/Agent*`), help source `HelpDocs/crm-guide.md` |
| `MudBlazorCrmApp.Blazor` | Blazor WASM entry point (`Program.cs`, `wwwroot`) |
| `MudBlazorCrmApp.Shared` | Shared models (entities, DTOs, `ApiErrorCodes`) |
| `MudBlazorCrmApp.Shared.Blazor` | UI: pages, MudBlazor components, `AppService` API client, **client side of the agent** (`Components/Agent*.razor`, `Services/Agent`, `wwwroot/js/agentDriver.js`, `wwwroot/js/agent/*.js`, `wwwroot/css/agent-panel.css`) |
| `MudBlazorCrmApp.Tests` | xUnit tests (agent service, guards, contracts, JS-graph contract, 40-question evaluation, safety set) |
| `e2e` | Playwright live suites (gated by `RUN_LIVE_E2E=1`), see `e2e/README.md` |

Frontend/backend contract parity must be kept in sync across `AgentToolSchemas` (server), `UiToolHandlers` and `AgentServerTools` (see `GEMINI.md`).

## Commands (Windows, .NET 10)

```powershell
$env:MSBuildEnableWorkloadResolver="false"
dotnet test MudBlazorCrmApp.Tests/MudBlazorCrmApp.Tests.csproj --no-restore
dotnet run --project MudBlazorCrmApp/MudBlazorCrmApp.csproj --launch-profile http   # http://localhost:5025
```

- If a running `MudBlazorCrmApp.exe` holds the output, builds fail with `MSB3027`; stop the process first.
- If restore fails because an extra NuGet source configured on the machine is unreachable (HTTP 403), restore with `dotnet restore MudBlazorCrmApp.sln --source https://api.nuget.org/v3/index.json`, then build with `--no-restore`. Do not edit the machine's NuGet configuration from here.
- Playwright clicks on MudBlazor `MudIconButton` (`agent-history-btn`, `agent-toggle-btn`) occasionally do not trigger Blazor `OnClick`; this is a known test-tool quirk.

## Running the agent demo

1. **Seed data.** In the `Development` environment a fresh database is seeded with demo users and sample CRM rows (`MudBlazorCrmApp/Data/SeedData.cs`, `MudBlazorCrmApp/*.Data.json`). Outside Development only a bootstrap admin is created, from `Seed:AdminEmail` / `Seed:AdminPassword`.
2. **Enable the agent.** `Agent:Enabled` is `false` in `appsettings.json`. Turn it on and point it at a model server in `MudBlazorCrmApp/appsettings.Development.json` (git-ignored; it holds a plaintext API key on the developer machine — never commit it) or with `dotnet user-secrets set "Agent:ApiKey" "<key>"` in `MudBlazorCrmApp`. `Agent:Provider` is `OpenAiCompatible` (default) or `Anthropic`. Every option and its default is in `Services/Agent/AgentOptions.cs`.
3. **Sign in, open the agent panel** (docked side bar on the left edge on wide screens, top band on narrow ones; see `agent-dock-left` in `agent-panel.css`) and pick a mode: Manual (asks before every write), Semi-Auto, Auto.
4. **Suggested demo prompts** (Persian or English): "How many customers do we have?" (read), "How do I add a lead?" (how-to, answered from `crm-guide.md`), "Open the pipeline page" (navigation), "Add a customer named X" (write, with permission prompt), "Delete customer X" (delete is guarded and asks by name).
5. **Regression evidence.** `AgentEvaluation40QTests` and the permanent safety set run in `dotnet test`; live runs are described in `browser-40q-report.md` and the `e2e` suites.

## Repository hygiene

- `MudBlazorCrmApp.Blazor/wwwroot/upload/` is ignored. Only the images referenced by the seed `*.Data.json` files are tracked (a fresh clone needs them for the demo). A new seed image needs `git add -f`; everything else in that folder is runtime output.
- Never commit API keys; `MudBlazorCrmApp/appsettings.Development.json` is git-ignored on purpose.
- Known vulnerable-package warnings should stay at zero: check with `dotnet list MudBlazorCrmApp.sln package --vulnerable --include-transitive`.
