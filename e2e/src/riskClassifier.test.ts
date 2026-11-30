import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

// Loads the real browser module (02-AgentRisk.js) with a stubbed window so the shipped classifier is
// what gets tested, not a copy.
const source = readFileSync(
  fileURLToPath(new URL('../../MudBlazorCrmApp.Shared.Blazor/wwwroot/js/agent/02-AgentRisk.js', import.meta.url)),
  'utf8',
);
const agent: Record<string, any> = { cleanText: (s: string) => String(s ?? '').replace(/\s+/g, ' ').trim() };
new Function('window', 'console', source)({ __agent: agent }, console);
const classify = (label: string, kind?: string): string => agent.classifyRisk(label, kind);

test('delete and confirm words keep their risk', () => {
  assert.equal(classify('Delete'), 'destructive');
  assert.equal(classify('Remove tag'), 'destructive');
  assert.equal(classify('حذف مشتری'), 'destructive');
  assert.equal(classify('Yes'), 'confirm');
  assert.equal(classify('بله'), 'confirm');
});

test('anything that sends or moves data out of the CRM is outbound, never silent', () => {
  for (const label of ['Send', 'Send Email', 'ارسال', 'ارسال ایمیل', 'Upload', 'Upload file', 'Export', 'Import', 'Share', 'آپلود', 'خروجی اکسل'])
    assert.equal(classify(label), 'outbound', label);
  assert.equal(classify('Save and Send'), 'outbound');
});

test('save words are unchanged', () => {
  for (const label of ['Save', 'Add Customer', 'Update Close Date', 'OK', 'ذخیره', 'افزودن'])
    assert.equal(classify(label), 'save', label);
});

test('exact dismiss labels are read, but Close/Cancel + an object changes a record', () => {
  for (const label of ['Cancel', 'Close', 'Back', 'انصراف', 'بستن', 'بازگشت', 'لغو'])
    assert.equal(classify(label), 'read', label);
  for (const label of ['Close Case', 'Close Opportunity', 'Cancel Sale', 'بستن تیکت', 'لغو سفارش'])
    assert.equal(classify(label), 'write', label);
});

test('state-changing verbs are write', () => {
  for (const label of ['Archive', 'Deactivate', 'Mark Complete', 'Reset Layout', 'Clear', 'غیرفعال کردن', 'بایگانی'])
    assert.equal(classify(label), 'write', label);
});

test('navigation and inspection labels are read', () => {
  for (const label of ['View Details', 'Back to list', 'Search', 'Filter', 'Edit', 'Next', 'جستجو', 'ویرایش', 'تنظیمات'])
    assert.equal(classify(label), 'read', label);
});

test('unknown buttons fail closed (ask) while unknown links are plain navigation (read)', () => {
  assert.equal(classify('Frobnicate'), 'ask');
  assert.equal(classify('Frobnicate', 'button'), 'ask');
  assert.equal(classify('Acme Corp', 'link'), 'read');
  assert.equal(classify('Send Report', 'link'), 'outbound');
  assert.equal(classify('Delete', 'link'), 'destructive');
});
