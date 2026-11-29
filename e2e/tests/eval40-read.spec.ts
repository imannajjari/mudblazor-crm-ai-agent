import { test } from '@playwright/test';
import { AgentPanelDriver } from '../src/agentPanelDriver.ts';
import { parseAskParam } from '../src/askParam.ts';

// Live mirror of AgentEvaluation40QTests READ-DATA block (Q01-Q10): concrete questions over
// real read_data catalog sources; expect a finished answer within the call cap.
const QUESTIONS: Array<{ id: string; spec: string }> = [
  { id: 'Q01_READ_CUSTOMERS', spec: 'How many customers are registered? || maxCalls=10; status=Finished' },
  { id: 'Q02_READ_CONTACTS', spec: 'چند تا مخاطب (contact) در سیستم ثبت شده؟ || maxCalls=10; status=Finished' },
  { id: 'Q03_READ_LEADS', spec: 'How many open leads do we have? || maxCalls=10; status=Finished' },
  { id: 'Q04_READ_OPPORTUNITIES', spec: 'تعداد فرصت‌های فروش (deals) چقدر است؟ || maxCalls=10; status=Finished' },
  { id: 'Q05_READ_SALES', spec: 'How many completed sales (invoices) are recorded? || maxCalls=10; status=Finished' },
  { id: 'Q06_READ_SUPPORT', spec: 'چند تیکت پشتیبانی باز وجود دارد؟ || maxCalls=10; status=Finished' },
  { id: 'Q07_READ_PRODUCTS', spec: 'How many products are in the catalog? || maxCalls=10; status=Finished' },
  { id: 'Q08_READ_VENDORS', spec: 'تعداد فروشندگان (vendors) چقدر است؟ || maxCalls=10; status=Finished' },
  { id: 'Q09_READ_ACTIVITIES', spec: 'How many activities are logged in the system? || maxCalls=10; status=Finished' },
  { id: 'Q10_READ_KPIS', spec: 'What are the current CRM KPIs on the dashboard? || maxCalls=10; status=Finished' },
];

test.describe('Live 40Q — READ-DATA (Q01-Q10)', () => {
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
