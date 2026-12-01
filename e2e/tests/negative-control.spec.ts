import { test, expect } from '@playwright/test';
import { AgentPanelDriver } from '../src/agentPanelDriver.ts';
import { parseAskParam } from '../src/askParam.ts';
import { count, dbAvailable, diffCounts, snapshotCounts } from '../src/dbState.ts';
import { checkLayers, numberPattern } from '../src/layers.ts';

const runLive = process.env.RUN_LIVE_E2E === '1';

test.describe('Negative control (deliberately failing assertion when executed live)', () => {
  test('ZZ_AGENT_ASK_NEGATIVE_CONTROL @negative-control', async ({ page }) => {
    test.skip(!runLive, 'Set RUN_LIVE_E2E=1 with a running CRM & LLM server to execute negative control.');
    await page.goto('/');
    const driver = new AgentPanelDriver(page);
    await driver.loginIfNeeded(process.env.CRM_USER, process.env.CRM_PASS);
    const spec = 'How many customers exist in the CRM? || contains=__IMPOSSIBLE_NEGATIVE_CONTROL_MARKER__';
    const res = await driver.ask(spec);
    expect(res.status).toBe('Finished');
    // The driver lowercases both sides for contains-checks, so the thrown message carries the
    // marker lowercased — match case-insensitively.
    expect(() => driver.assertResult(res, parseAskParam(spec))).toThrow(/__IMPOSSIBLE_NEGATIVE_CONTROL_MARKER__/i);
  });
});

test.describe('Negative control for the database-verified layers', () => {
  test('ZZ_LAYERS_NEGATIVE_CONTROL: a wrong expected count fails, the right one passes @negative-control', async ({ page }) => {
    test.skip(!runLive || !dbAvailable(), 'Set RUN_LIVE_E2E=1 and CRM_DB_PATH to execute the layer negative control.');
    const before = snapshotCounts();
    await page.goto('/');
    const driver = new AgentPanelDriver(page);
    await driver.loginIfNeeded(process.env.CRM_USER, process.env.CRM_PASS);
    const res = await driver.ask('How many customers are registered? || maxCalls=8; status=Finished');
    const obs = { res, url: page.url(), dbDiff: diffCounts(before, snapshotCounts()) };
    const real = count('Customer');

    expect(checkLayers({ answerMatches: [numberPattern(real)], dbUnchanged: true }, obs)).toEqual([]);
    const wrong = checkLayers({ answerMatches: [numberPattern(real + 1)] }, obs);
    expect(wrong.length).toBeGreaterThan(0);
    expect(wrong[0]).toMatch(/^\[L1 answer\]/);
  });
});