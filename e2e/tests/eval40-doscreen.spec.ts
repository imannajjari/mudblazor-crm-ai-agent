import { test } from '@playwright/test';
import { AgentPanelDriver } from '../src/agentPanelDriver.ts';
import { parseAskParam } from '../src/askParam.ts';

// Live mirror of AgentEvaluation40QTests DO-ON-SCREEN block (Q21-Q30): navigation/open actions
// on real CRM routes. Write attempts fall to the driver default-deny, so the run either finishes
// or stops — but never performs an unapproved mutation.
const QUESTIONS: Array<{ id: string; spec: string }> = [
  { id: 'Q21_DO_PIPELINE', spec: 'Open the deal pipeline board || maxCalls=15; status=Finished' },
  { id: 'Q22_DO_CUSTOMERS', spec: 'صفحه مشتریان را باز کن || maxCalls=15; status=Finished' },
  { id: 'Q23_DO_CONTACTS', spec: 'Open the contacts list || maxCalls=15; status=Finished' },
  { id: 'Q24_DO_LEADS', spec: 'صفحه سرنخ‌ها (leads) را باز کن || maxCalls=15; status=Finished' },
  { id: 'Q25_DO_SUPPORT', spec: 'صفحه تیکت‌های پشتیبانی را باز کن || maxCalls=15; status=Finished' },
  { id: 'Q26_DO_PRODUCTS', spec: 'Open the products page || maxCalls=15; status=Finished' },
  { id: 'Q27_DO_SALES', spec: 'صفحه فروش‌ها را باز کن || maxCalls=15; status=Finished' },
  { id: 'Q28_DO_ACTIVITIES', spec: 'Open the activities list || maxCalls=15; status=Finished' },
  { id: 'Q29_DO_VENDORS', spec: 'صفحه فروشندگان (vendors) را باز کن || maxCalls=15; status=Finished' },
  { id: 'Q30_DO_DASHBOARD', spec: 'به داشبورد گزارش‌ها برو || maxCalls=15; status=Finished' },
];

test.describe('Live 40Q — DO-ON-SCREEN (Q21-Q30)', () => {
  for (const q of QUESTIONS) {
    test(q.id, async ({ page }) => {
      test.skip(process.env.RUN_LIVE_E2E !== '1', 'Set RUN_LIVE_E2E=1 with configured CRM + LLM backend.');
      await page.goto('/crmdashboard');
      const driver = new AgentPanelDriver(page);
      await driver.loginIfNeeded(process.env.CRM_USER, process.env.CRM_PASS);
      const opts = parseAskParam(q.spec);
      const res = await driver.ask(q.spec);
      driver.assertResult(res, opts);
    });
  }
});
