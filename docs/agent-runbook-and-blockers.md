# AI UI Agent Operational Runbook & Blocker Log

## 1. Environment & CLI Workarounds (Windows)
- **Build & Test (`.NET 10` workload resolver workaround):**
  ```powershell
  $env:MSBuildEnableWorkloadResolver="false"
  # run from the repository root
  dotnet test MudBlazorCrmApp.Tests/MudBlazorCrmApp.Tests.csproj --no-restore
  ```
- **Run Server (`http://localhost:5025`):**
  ```powershell
  $env:MSBuildEnableWorkloadResolver="false"
  $env:ASPNETCORE_ENVIRONMENT="Development"
  dotnet run --no-build --project MudBlazorCrmApp/MudBlazorCrmApp.csproj --urls "http://localhost:5025"
  ```
- **Git Push (`agent-repo main`):**
  ```powershell
  $env:GIT_TERMINAL_PROMPT="0"
  git -c credential.helper= -c credential.helper=manager push agent-repo main
  ```

## 2. Mandatory Gates & Resilience Rules
- **Code Review Gate:** Before every `git commit` or `git push`, a separate Code Review agent must review `git diff` against `.agents/skills/code-review-protocol/SKILL.md` and `GEMINI.md` (5-tier severity, confidence labels, SOLID principles, `<= 250 LOC` classes, `<= 50 LOC` methods, no silent `catch { }`, no hardcoding).
- **Critical Blocker Policy:** If a task hits an unresolvable critical blocker, document it below and continue to the next task without pushing broken changes.
- **Browser Test Hang Policy:** If a browser E2E run stalls for >1–2 minutes, inspect a screenshot; if unresponsive, skip browser E2E and rely on `dotnet test` + live API/unit verification.
- **Read-Only Blueprint:** Never modify the external `AI Agent` blueprint repository (it lives outside this repository) unless explicitly instructed by the user.
- **AFK Shutdown Policy:** Only run `shutdown /s /f /t 0` when the user is AFK and all tasks are completed or documented. (User returned at `02:33+03:30`; do not auto-shutdown without explicit re-confirmation.)

## 3a. Status 2026-12-01 (read this first after a compact)
- **Merged to `main`:** PR #6 (phases 0-2: safety fixes, residual tests, server-side per-task tally `AgentTaskBudgetTracker`, mode-picker untrusted-event guard) and PR #8 (phases 3-6: marker-parity and price tests, `e2e/src/safetySet.md`, status blocks in `docs/blueprint-gap-analysis.md`). Baseline: `dotnet test` = **323 passed, 0 failed** at PR #8 (326 after PR #10, 329 with PR #11); `e2e/src/riskClassifier.test.ts` = 14 passed.
- **Decided:** D-P1 keep the static price table (unknown model = configured fallback price); D-P3 no change to the `CLAUDE.md` demo-scope list; 2.5 JS guard on the mode picker; 2.7 server tally.
- **Open (not done):**
  - Phase 3: `go_to_page` settles with a timer; no editable grid cells. (Merged in PR #10: `navRoutes` only on the first snapshot and `scan_screen`; `viewportWidth`; `clear_filters` asks light permission; multi-select `pick_option` keeps ticked options, ticked = checkbox icon, not `mud-selected-item`; grid `footerCount` reads the range caption.)
  - Phase 4: BM25 ranking (`AgentHelpService.Search`), `HelpSessionStore` and the `AgentPrompts` side-prompt constants already exist; PR #11 adds `SideCallCircuitBreaker` for the help side calls. Still open: some Persian/English literals remain (129 `AGENT_*` keys), `GetHowToTools()` is the small set.
  - Phase 6: no real 40-question set; no JS unit tests for fields/snapshot; no three-layer Playwright assertions or negative control; live specs only for S03 and S04.
  - Unverified: 2.2, 2.3, 2.6, 2.8. Medium findings kept: `set_field` toggles a multi-select off if the value is already selected; `openCombo` reads any open popover; `MarkJustSavedNewRecord` may block a legitimate second Add.
  - Residual gaps: a modified client that fakes a first step or changes the goal/chat key resets the tally (hard backstop is `MaxStepsPerDay`); the hidden native mode `<select>` still accepts a scripted `change`; the save permission prompt was not observed live (model server answered ~1 call/min).
  - `AddAgentKnowledge.Designer.cs` `BuildTargetModel` is empty (harmless at runtime).
- **Workflow tips:** the browse tool opens background tabs, where CSS animations do not run: a MudDialog stays at opacity 0, so the snapshot reports inDialog=false until the tab is active (not a product bug). The app is Blazor WebAssembly: build the whole solution (dotnet build MudBlazorCrmApp.sln --no-restore) before a live run, and use a fresh origin (127.0.0.1 instead of localhost) if the browser reports SRI errors for _framework/*.pdb from an older build. build and test in a clean worktree (`git worktree add --detach <dir> <ref>`, then `dotnet restore MudBlazorCrmApp.sln --source https://api.nuget.org/v3/index.json`, then `dotnet test ... --no-restore`), because a running dev server can lock `bin`. `*.md` is git-ignored: use `git add -f` for new docs. Live check: seed login `adminuser@example.com` / `testUser123!` on a fresh SQLite DB; never print or commit the API key in `appsettings.Development.json`.
- **Leftover:** branch `fix/agent-post-save-loop-and-token-cost` (another session) holds two extra commits of mine (`6f8b317` and its revert `39afde9`); not cleaned up, waiting for the owner's decision.
## 3. Verified Baseline & Known Issues
- **Re-measured 2026-12-01 (phase 0, `main`, with the 9 uncommitted files):** `dotnet test` = `279 passed` at the start of phase 0; `294 passed, 0 failed` after the phase 1-2 tests (branch `blueprint-alignment-phase-1-2`). Build warnings only: `SYSLIB0026` (`AgentLoopbackTests.cs:37`), `xUnit2031` (`AgentExtendedTests.cs:1392`). The `67/67` figure below is the older baseline. `MSB3027` came from Visual Studio locking `MudBlazorCrmApp.Shared.Blazor.dll`; it cleared after Visual Studio was closed. `e2e` `node --test src/riskClassifier.test.ts` (via `npx tsx`) = 12 passed, 0 failed (14 after phase 2).
- **Verified (`67/67 Passed`):** `AgentServiceTests` (14) + `AgentExtendedTests` (12, covering M2/M4/M5, Wave 1, Wave 2, H3 chunking, and PR #1 review fixes) + `AgentEvaluation40QTests` (40Q CRM Eval Set + `PermanentSafetySet_S01ToS10_Passes100Percent`).
- **PR #1 (`help-chunking-improvement` -> `main`) Summary:**
  - **Wave 1 & 2 Security/Resilience:** Knowledge write/read bilingual guards (`AgentKnowledgeGuard`, `AgentKnowledgeWriteGuard`), attachment magic-byte/Zip-Bomb/pixel-bomb guards & nested JSON `<attachment>` redaction (`AgentAttachmentParser`, `AgentAttachmentService`, `AgentAttachmentController`), `AllowAlways` restricted to `light`/`export`, expanded `BlockedRoutes` + `[Authorize(Roles="Administrator")]` on `AuditLogController`, `AgentLoopGuards`, `AgentSafetyState` (`DeleteTaskRequested`, `CheckWrongRecord`, `CheckReplacedDelete`, `CheckFileSaveConfirmationNeeded`), `BusinessToolRegistry`, and missing UI/grid handlers (`scan_menus`, `scan_tabs`, `scan_context_menu`, `scroll_grid`, `select_tree_node`, `search_settings`, `clear_filters`, `sort_grid`, `right_click`, `upload_file_to_screen`).
  - **H3 Help Chunking & Review Fixes:** `SectionParser` + `HelpSection` split H2/H3 markdown docs with fenced-code awareness; `AgentHelpService.GetPage` aggregates matched H2+H3 chunks up to 8000 chars; `crm-guide.md` Section 15 verified against actual `Add*.razor`/`Update*.razor`, `Reports.razor`, and controllers; `AgentServerGuard.ExtractGoalText` unwraps `Goal:`/`[att:...]` for `IsHowToQuestion` and `AgentHelpLlmAdvisor`; `AgentService.BuildInitialContextAsync` supports multi-turn new tasks; `AgentOptions` consumers wired for `FastModel`, `VisionModel`, `MaxStepsPerDay`, and `HistoryDays`.
- **UI & Driver Enhancements (`3017029`–`27d0642`):** Floating resizable ChatGPT-style `AgentPanel`, pointer-capture drag, `z-index` layering above `MudDialog`/`MudSelect`, live `navRoutes` in snapshot, and `Visual Spotlight` (`spotlightElement`).
- **Verified Live E2E (`adminuser@example.com`):** `read_data` (`dashboard_kpis`), Markdown bold rendering, `go_to_page("Customers")` -> `/Customer`, permission prompt (`اجازه این بار`), saving customer `315` (`تستی ایجنت تست`), and `/api/agentchat` persistence.
- **File Lock Note:** If the app is still running from `bin\Debug` (for example after Visual Studio stopped debugging and the app process was left behind), a build fails with `MSB3021`/`MSB3027` on `MudBlazorCrmApp.dll`. The `StopLeftoverApp` target in `MudBlazorCrmApp/MudBlazorCrmApp.csproj` now runs `scripts/stop-running-app.ps1` before every build and stops only the `dotnet.exe` process that runs this project's DLL. Stopping the app manually still works: `Stop-Process -Id <pid>`.
- **Agent UI driver (2026-12-01):** Dropdown (MudSelect) open/pick, `set_field` on a select, id lookup with Persian half-spaces, and the list "افزودن" (no permission question when no form is open) were changed in `wwwroot/js/agent/01-05`. The page-add duplicate guard (`MarkJustSavedNewRecord` after a save by an Add button on a page) is in `UiToolHandlers.cs`; it can block a legitimate second Add until a non-add click clears it.
- **Build side effect (Debug, Windows):** `MudBlazorCrmApp.csproj` runs `scripts/stop-running-app.ps1` before every Debug build. It force-stops every `dotnet.exe` whose command line contains the full path of `MudBlazorCrmApp.dll`, so a `dotnet run` or a Visual Studio debug session of the same DLL is ended by the next build. A server started as `MudBlazorCrmApp.exe` (apphost) is not matched and still causes MSB3027.
- **Known Playwright Quirk:** Automated Playwright clicks on MudBlazor `MudIconButton` (`agent-history-btn` / `agent-toggle-btn`) occasionally fail to trigger Blazor `OnClick` even when human clicks succeed immediately.
