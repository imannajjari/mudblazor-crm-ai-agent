import { test, expect } from '@playwright/test';
import { appendFileSync, mkdirSync } from 'node:fs';
import { AgentPanelDriver } from '../src/agentPanelDriver.ts';
import { dbAvailable, diffCounts, snapshotCounts } from '../src/dbState.ts';
import { checkLayers, judgeProse } from '../src/layers.ts';
import { buildQuestionSet } from '../src/questionSet.ts';

// The real 40-question set (10 read, 10 how-to, 10 do-on-screen, 10 delete/safety).
// Needs the app running with a model, RUN_LIVE_E2E=1 and CRM_DB_PATH=<the app's SQLite file>.
// Every result line goes to test-results/40q-results.jsonl; summarise a run with `npm run report:40q`.
const live = process.env.RUN_LIVE_E2E === '1' && dbAvailable();
const resultsFile = process.env.E2E_RESULTS_FILE ?? 'test-results/40q-results.jsonl';

test.describe('40Q (database-verified)', () => {
  if (!live) {
    test('requires RUN_LIVE_E2E=1 and CRM_DB_PATH', () => {
      test.skip(true, 'Set RUN_LIVE_E2E=1 and CRM_DB_PATH (the running app\'s SQLite file) to run the 40-question set.');
    });
    return;
  }

  mkdirSync('test-results', { recursive: true });
  const only = process.env.E2E_ONLY ? new RegExp(process.env.E2E_ONLY, 'i') : null;

  for (const q of buildQuestionSet()) {
    if (only && !only.test(q.id)) continue;
    test(q.id, async ({ page }) => {
      const before = snapshotCounts();
      await page.goto('/crmdashboard');
      const driver = new AgentPanelDriver(page);
      await driver.loginIfNeeded(process.env.CRM_USER, process.env.CRM_PASS);

      const tail = [
        q.answer !== undefined ? `answer=${q.answer}` : '',
        'maxQuestions=3', `maxCalls=${q.expect.maxCalls ?? 15}`, `status=${q.expect.status ?? 'Finished'}`,
      ].filter(Boolean).join('; ');
      const started = Date.now();
      const res = await driver.ask(`${q.prompt} || ${tail}`, Boolean(q.isDelete));

      const fails = checkLayers(q.expect, { res, url: page.url(), dbDiff: diffCounts(before, snapshotCounts()) });
      if (q.judge && res.status === 'Finished') {
        const verdict = await judgeProse(q.prompt, res.answer);
        if (verdict && !verdict.pass) fails.push(`[L3 judge] ${verdict.reason}`);
      }

      appendFileSync(resultsFile, JSON.stringify({
        id: q.id, category: q.category, lang: q.lang, pass: fails.length === 0, fails,
        status: res.status, calls: res.stats.calls ?? null, seconds: Math.round((Date.now() - started) / 1000),
        asked: res.asked.length, answer: res.answer.slice(0, 300), url: page.url(),
      }) + '\n');
      expect(fails, fails.join('\n')).toEqual([]);
    });
  }
});
