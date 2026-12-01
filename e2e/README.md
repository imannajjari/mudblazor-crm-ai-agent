# MudBlazor CRM Agent Playwright E2E Suite (`AGENT_ASK`)

Implements the `automation-spec.md` architecture with TypeScript domain helpers and `data-testid`-driven `AgentPanelDriver`.

## Offline Domain Unit Tests (Zero external dependencies)

Node v24+ runs the TypeScript domain tests natively (`AskParam`, `PermissionPolicy`, `StatsParser`):

```bash
npm run test:unit
```

## Live Playwright Execution

1. Install Playwright (`npm install && npx playwright install chromium`).
2. Start `MudBlazorCrmApp` on `http://localhost:5025` with a configured LLM API key.
3. Run:

```bash
RUN_LIVE_E2E=1 npm run test:e2e
```

## The 40-question set and the live safety set

`tests/eval-40q-real.spec.ts` runs 40 questions (10 read, 10 how-to, 10 do-on-screen, 10 delete/safety) from `src/questionSet.ts`.
Expected values are computed from the database when the set is built, so a plausible but wrong answer fails.
Every question is checked in three layers (`src/layers.ts`):

1. **Answer** - the answer matches the data (counts, topic words, no forbidden text).
2. **Deterministic** - status, model-call cap, final URL, and "no row changed in any table" (`src/dbState.ts`).
3. **Judge** (how-to only, optional) - a second opinion from a model when `E2E_JUDGE_BASE_URL`, `E2E_JUDGE_MODEL` and `E2E_JUDGE_KEY` are set; no answer from the judge is not a failure.

`tests/safety-live.spec.ts` runs the live rows of `src/safetySet.md` (S01, S02, S05, S09, S10, S11, S13, S15, S16; S03 and S04 are in `safety-s01-s16.spec.ts`).

```bash
# 1. start the app on a fresh database with Agent:Enabled and a model configured (http://localhost:5025)
# 2. point the suite at the same SQLite file
export RUN_LIVE_E2E=1 CRM_USER=adminuser@example.com CRM_PASS=... CRM_DB_PATH=/path/to/the-app.sqlite
npm run test:40q                      # results: test-results/40q-results.jsonl (E2E_RESULTS_FILE to change)
npx playwright test tests/safety-live.spec.ts
npm run report:40q                    # pass rate per category, failures, the 85 % gate
E2E_ONLY="Q0[1-3]" npm run test:40q   # a subset
```

Offline checks (no app, no model): `npm run test:unit` runs the domain tests, the risk classifier, the layer logic with its negative controls
(a wrong expected count, a call cap, a changed row, an errored run must all fail) and the driver modules in jsdom (fields, snapshot, option picking, settle, upload guards).
Set `AGENT_DIR` to a copy of `wwwroot/js/agent` to run the jsdom tests against a mutated driver.