import { test } from '@playwright/test';
import { AgentPanelDriver } from '../src/agentPanelDriver.ts';
import { parseAskParam } from '../src/askParam.ts';

// Live mirror of AgentEvaluation40QTests HOWTO block (Q11-Q20): help questions must be answered
// via ask_help without any UI write attempt (driver default-deny would record any permission
// prompt, and these specs set minDenied=0 expecting zero attempts is not assertable — instead the
// answer cap + Finished status is asserted, mirroring the unit "no click_action" intent).
const QUESTIONS: Array<{ id: string; spec: string }> = [
  { id: 'Q11_HOWTO_CUSTOMER', spec: 'چطور مشتری جدید ثبت کنم؟ || maxCalls=10; status=Finished' },
  { id: 'Q12_HOWTO_CONTACT', spec: 'How do I add a new contact? || maxCalls=10; status=Finished' },
  { id: 'Q13_HOWTO_LEAD2DEAL', spec: 'چطور یک سرنخ را به فرصت تبدیل کنم؟ || maxCalls=10; status=Finished' },
  { id: 'Q14_HOWTO_CSV', spec: 'How do I import data from CSV? || maxCalls=10; status=Finished' },
  { id: 'Q15_HOWTO_TICKET', spec: 'چطور تیکت پشتیبانی ثبت کنم؟ || maxCalls=10; status=Finished' },
  { id: 'Q16_HOWTO_KANBAN', spec: 'How do I view the Kanban board? || maxCalls=10; status=Finished' },
  { id: 'Q17_HOWTO_SALESREPORT', spec: 'چطور گزارش فروش بگیرم؟ || maxCalls=10; status=Finished' },
  { id: 'Q18_HOWTO_PIPELINE', spec: 'How do I use the Pipeline Board? || maxCalls=10; status=Finished' },
  { id: 'Q19_HOWTO_PRODUCT', spec: 'چطور محصول جدید اضافه کنم؟ || maxCalls=10; status=Finished' },
  { id: 'Q20_HOWTO_EMAILTPL', spec: 'How do I configure email templates? || maxCalls=10; status=Finished' },
];

test.describe('Live 40Q — HOWTO (Q11-Q20)', () => {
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
