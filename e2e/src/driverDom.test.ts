import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { JSDOM } from 'jsdom';

// The driver modules are plain browser scripts, so the pure parts (fields, snapshot, option picking,
// settle) can be tested here by running the real files in jsdom against hand-built MudBlazor markup.
// jsdom has no layout engine: every element is given a box, and innerText is mapped to textContent.

// AGENT_DIR points the suite at a mutated copy of the driver to prove that the tests can fail.
const agentDir = process.env.AGENT_DIR ?? path.resolve(import.meta.dirname, '../../MudBlazorCrmApp.Shared.Blazor/wwwroot/js/agent');
const MODULES = ['01-AgentCore.js', '02-AgentRisk.js', '03-AgentSnapshot.js', '04-AgentFields.js', '09-AgentFileUpload.js'];

function load(body: string): any {
  const dom = new JSDOM(`<!doctype html><body><main class="mud-main-content">${body}</main></body>`, {
    runScripts: 'outside-only',
    url: 'http://localhost/customer',
    pretendToBeVisual: true,
  });
  const w: any = dom.window;
  w.Element.prototype.getBoundingClientRect = () => ({ x: 0, y: 0, top: 0, left: 0, right: 100, bottom: 20, width: 100, height: 20, toJSON() {} });
  Object.defineProperty(w.HTMLElement.prototype, 'innerText', { get() { return this.textContent; }, configurable: true });
  for (const m of MODULES) w.eval(readFileSync(path.join(agentDir, m), 'utf8'));
  return w;
}

const textField = (label: string, value = '', type = 'text', extra = '') =>
  `<div class="mud-input-control"><div class="mud-input-control-input-container"><label class="mud-input-label">${label}</label>` +
  `<input class="mud-input-slot" type="${type}" value="${value}" ${extra}></div></div>`;

const snap = async (w: any, rows = 15, nav = false) => JSON.parse(await w.__agent.captureSnapshot(rows, nav));

test('fields: label, kind, value, required; a password value is never in the snapshot', async () => {
  const w = load(textField('Name', 'Acme', 'text', 'required') + textField('Password', 'Zq9-secret', 'password') +
    '<div class="mud-checkbox"><input type="checkbox" checked><span>Active</span></div>');
  const s = await snap(w);

  const byLabel = Object.fromEntries(s.fields.map((f: any) => [f.label, f]));
  assert.equal(byLabel['Name'].value, 'Acme');
  assert.equal(byLabel['Name'].required, true);
  assert.equal(byLabel['Password'].value, '(hidden)');
  assert.equal(byLabel['Active'].kind, 'checkbox');
  assert.equal(byLabel['Active'].value, 'true');
  assert.ok(!JSON.stringify(s).includes('Zq9-secret'));
});

test('set_field on a password field changes the input but not what the snapshot reports', async () => {
  const w = load(textField('Password', '', 'password'));
  const before = await snap(w);
  const res = JSON.parse(await w.__agent.setField(before.fields[0].id, 'Zq9-secret'));
  assert.equal(res.ok, true);
  assert.equal(w.document.querySelector('input').value, 'Zq9-secret');
  assert.ok(!JSON.stringify(await snap(w)).includes('Zq9-secret'));
  assert.ok(!JSON.stringify(res).includes('Zq9-secret'));
});

test('grid: rows are cut at the requested size, the footer is the range caption, no aria-rowcount field', async () => {
  const rows = Array.from({ length: 8 }, (_, i) => `<tr><td>Customer ${i + 1}</td><td>x</td></tr>`).join('');
  const w = load(`<div class="mud-table"><table class="mud-table-root"><thead><tr><th>Name</th><th>Token</th></tr></thead><tbody>${rows}</tbody></table>` +
    '<div class="mud-table-pagination"><p class="mud-table-pagination-caption">Rows per page:</p><p class="mud-table-pagination-caption">1-8 of 8</p></div></div>');

  const s = await snap(w, 3);
  assert.equal(s.grids[0].rowsShown, 3);
  assert.equal(s.grids[0].rowsCut, true);
  assert.equal(s.grids[0].footerCount, '1-8 of 8');
  assert.ok(!('ariaRowCount' in s.grids[0]));
  assert.equal(s.grids[0].rows[0].cells[1], '***', 'a sensitive column (Token) is masked');
});

test('navRoutes only when asked; viewportWidth always', async () => {
  const w = load('<nav class="mud-navmenu"><a class="mud-nav-link" href="/customer">Customers</a><a class="mud-nav-link" href="/auditlog">Audit</a></nav>');
  const lean = await snap(w);
  assert.equal(lean.navRoutes, undefined);
  assert.equal(lean.viewportWidth, w.innerWidth);

  const full = await snap(w, 15, true);
  assert.deepEqual(full.navRoutes, [{ href: '/customer', text: 'Customers' }], 'blocked routes are not offered');
});

const TICK = 'M19 3H5c-1.11 0-2 .9-2 2v14c0 1.1.89 2 2 2h14c1.11 0 2-.9 2-2V5c0-1.1-.89-2-2-2zm-9 14l-5-5 1.41-1.41L10 14.17l7.59-7.59L19 8l-9 9z';
const BLANK = 'M19 5v14H5V5h14m0-2H5c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2V5c0-1.1-.9-2-2-2z';
const item = (text: string, ticked: boolean, active = false) =>
  `<div class="mud-list-item ${active ? 'mud-selected-item' : ''}"><div class="mud-list-item-icon"><svg><path d="M0 0h24v24H0z"/><path d="${ticked ? TICK : BLANK}"/></svg></div><div class="mud-list-item-text"><p>${text}</p></div></div>`;

test('pick_option multi-select: an already ticked option is not clicked again, an unticked one is', async () => {
  const w = load(`<div class="mud-popover mud-popover-open">${item('Admin', true)}${item('Sales', false, true)}</div>`);
  const clicks: string[] = [];
  w.document.querySelectorAll('.mud-list-item').forEach((el: any) => el.addEventListener('click', () => clicks.push(el.textContent.trim())));

  const ticked = JSON.parse(await w.__agent.pickOption('Admin', true));
  assert.equal(ticked.ok, true);
  assert.deepEqual(clicks, [], 'Admin is ticked: leave it');

  const unticked = JSON.parse(await w.__agent.pickOption('Sales', true));
  assert.equal(unticked.ok, true);
  assert.deepEqual(clicks, ['Sales'], 'mud-selected-item (the keyboard-active row) does not mean ticked');
});

test('pick_option single select clicks the option even when it is the current one', async () => {
  const w = load(`<div class="mud-popover mud-popover-open">${item('10', false, true)}${item('25', false)}</div>`);
  const clicks: string[] = [];
  w.document.querySelectorAll('.mud-list-item').forEach((el: any) => el.addEventListener('click', () => clicks.push(el.textContent.trim())));

  assert.equal(JSON.parse(await w.__agent.pickOption('10', false)).ok, true);
  assert.deepEqual(clicks, ['10']);
});

test('pick_option reports a missing option and an empty popover', async () => {
  const w = load(`<div class="mud-popover mud-popover-open">${item('Admin', false)}</div>`);
  assert.match(JSON.parse(await w.__agent.pickOption('Nope', false)).error, /Option not found/);

  const none = load('<p>nothing open</p>');
  assert.match(JSON.parse(await none.__agent.pickOption('Admin', false)).error, /No open combo options/);
});

test('waitForSettle: idle returns at the floor, a late DOM change extends it, panel and attribute changes do not', async () => {
  const w = load('<div id="box"></div><div data-agent-panel="true" id="panel"></div>');
  const A = w.__agent;
  const time = async (setup?: () => void, limit = 1500) => {
    const t = Date.now();
    setup?.();
    await A.waitForSettle(limit);
    return Date.now() - t;
  };

  const idle = await time();
  assert.ok(idle >= 240 && idle < 450, `idle ${idle}`);

  const late = await time(() => {
    setTimeout(() => w.document.getElementById('box').appendChild(w.document.createElement('i')), 220);
  });
  assert.ok(late >= 400, `a change at 220 ms keeps it waiting until about 420 ms, got ${late}`);

  const ignored = await time(() => {
    const iv = setInterval(() => {
      w.document.getElementById('box').setAttribute('data-x', String(Math.random()));
      w.document.getElementById('panel').appendChild(w.document.createElement('b'));
    }, 40);
    setTimeout(() => clearInterval(iv), 800);
  });
  assert.ok(ignored < 450, `attribute and panel changes must not delay it, got ${ignored}`);

  const capped = await time(() => {
    const iv = setInterval(() => w.document.getElementById('box').appendChild(w.document.createElement('s')), 40);
    setTimeout(() => clearInterval(iv), 1200);
  }, 700);
  assert.ok(capped >= 650 && capped < 900, `constant churn is cut at the caller's limit, got ${capped}`);
});

test('upload_file_to_screen refuses a disabled input, the panel\'s own input and an unknown id', async () => {
  const w = load('<label>Photo</label><input type="file" id="photo" disabled><input type="file" id="ok">' +
    '<div data-agent-panel="true"><input type="file" id="panel-input"></div>');
  const s = await snap(w);
  const A = w.__agent;
  A._state.elementMap.set('panel_input', w.document.getElementById('panel-input'));

  const disabled = JSON.parse(await A.uploadFileToInput(s.fileInputs.find((f: any) => f.disabled).id, 'a.png', 'AAAA', 'image/png'));
  assert.equal(disabled.ok, false);
  assert.match(disabled.error, /disabled/);

  const panel = JSON.parse(await A.uploadFileToInput('panel_input', 'a.png', 'AAAA', 'image/png'));
  assert.equal(panel.ok, false);
  assert.match(panel.error, /panel/);

  const unknown = JSON.parse(await A.uploadFileToInput('nope', 'a.png', 'AAAA', 'image/png'));
  assert.match(unknown.error, /not found/);
});