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
const classify = (label: string, kind?: string, formOpen?: boolean): string => agent.classifyRisk(label, kind, formOpen);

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

test('an Add button on a list only opens a form (read); inside an open form it saves', () => {
  for (const label of ['Add', 'New', 'افزودن', 'جدید'])
    assert.equal(classify(label, 'button', false), 'read', label);
  for (const label of ['Add', 'افزودن'])
    assert.equal(classify(label, 'button', true), 'save', label);
  assert.equal(classify('افزودن'), 'save');
  assert.equal(classify('Add Customer', 'button', false), 'save');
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

test('money, downloads and replies are outbound; printing is read', () => {
  for (const label of ['Download', 'Download PDF', 'Pay', 'Refund', 'Reply', 'دانلود', 'پرداخت', 'بازپرداخت', 'پاسخ', 'ورود اطلاعات'])
    assert.equal(classify(label), 'outbound', label);
  assert.equal(classify('Print'), 'read');
});

test('pay/reply/refund words only count on buttons: a link that merely names a page stays read', () => {
  assert.equal(classify('Pay', 'button'), 'outbound');
  assert.equal(classify('Payments report', 'link'), 'read');
  assert.equal(classify('گزارش پرداخت‌ها', 'link'), 'read');
  assert.equal(classify('پرداخت', 'button'), 'outbound');
  assert.equal(classify('Download report', 'link'), 'outbound');
});

test('Persian wording matches the English one (mark-all-read is write, register is not a save)', () => {
  assert.equal(classify('Mark all read'), 'write');
  assert.equal(classify('خواندن همه'), 'write');
  assert.equal(classify('ثبت‌نام'), 'ask');
  assert.equal(classify('ثبت نام'), 'ask');
  assert.equal(classify('ثبت مشتری'), 'save');
});

// The C# gate (AgentPermissionGateRiskTests) has a prompt expectation for each of these values.
test('the classifier only ever emits risk values the permission gate knows', () => {
  const known = new Set(['destructive', 'confirm', 'outbound', 'save', 'write', 'read', 'ask']);
  const labels = ['Delete', 'Yes', 'Send', 'Save', 'Close Case', 'Cancel', 'View', 'Frobnicate', 'Export', 'Archive',
    'Download', 'Pay', 'حذف', 'ارسال', 'ذخیره', 'لغو سفارش', 'بستن', 'ثبت‌نام', '', '   ', 'OK'];
  for (const label of labels)
    for (const kind of [undefined, 'button', 'link'])
      assert.ok(known.has(classify(label, kind)), `${JSON.stringify(label)}/${kind} -> ${classify(label, kind)}`);
});

test('unknown buttons fail closed (ask) while unknown links are plain navigation (read)', () => {
  assert.equal(classify('Frobnicate'), 'ask');
  assert.equal(classify('Frobnicate', 'button'), 'ask');
  assert.equal(classify('Acme Corp', 'link'), 'read');
  assert.equal(classify('Send Report', 'link'), 'outbound');
  assert.equal(classify('Delete', 'link'), 'destructive');
});

test('only a trusted event may operate the mode picker', () => {
  const inPicker = { closest: (sel: string) => (sel.includes('.agent-mode__menu') ? {} : null) };
  const elsewhere = { closest: () => null };
  assert.equal(agent.shouldDropModePickerEvent({ isTrusted: false, target: inPicker }), true);
  assert.equal(agent.shouldDropModePickerEvent({ isTrusted: true, target: inPicker }), false);
  assert.equal(agent.shouldDropModePickerEvent({ isTrusted: false, target: elsewhere }), false);
  assert.equal(agent.shouldDropModePickerEvent(undefined), false);
});

test('the grid header "Add filter" only opens a filter row (read)', () => {
  assert.equal(classify('Add filter', 'button'), 'read');
  assert.equal(classify('Add filter', 'button', true), 'read');
  assert.equal(classify('Add', 'button', true), 'save');
});
