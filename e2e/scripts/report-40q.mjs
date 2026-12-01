// Summarises test-results/40q-results.jsonl (or the files given as arguments) as Markdown:
// pass rate per category, the failing questions with their reasons, and the gate (85 %).
import { readFileSync } from 'node:fs';

const files = process.argv.slice(2);
if (files.length === 0) files.push('test-results/40q-results.jsonl');

for (const file of files) {
  const rows = readFileSync(file, 'utf8').split('\n').filter(Boolean).map(l => JSON.parse(l));
  const byCat = new Map();
  for (const r of rows) {
    const c = byCat.get(r.category) ?? { pass: 0, total: 0 };
    c.total++;
    if (r.pass) c.pass++;
    byCat.set(r.category, c);
  }
  const pass = rows.filter(r => r.pass).length;
  const pct = rows.length ? Math.round((pass / rows.length) * 1000) / 10 : 0;
  const calls = rows.map(r => r.calls).filter(n => typeof n === 'number');
  const avgCalls = calls.length ? (calls.reduce((a, b) => a + b, 0) / calls.length).toFixed(1) : 'n/a';
  const avgSec = rows.length ? Math.round(rows.reduce((a, r) => a + r.seconds, 0) / rows.length) : 0;

  console.log(`### ${file}`);
  console.log(`\n${pass}/${rows.length} passed (${pct} %), average ${avgCalls} model calls and ${avgSec} s per question. Gate: 85 % -> ${pct >= 85 ? 'MET' : 'NOT MET'}\n`);
  console.log('| Category | Passed |\n|---|---|');
  for (const [cat, c] of byCat) console.log(`| ${cat} | ${c.pass}/${c.total} |`);
  const failed = rows.filter(r => !r.pass);
  if (failed.length) {
    console.log('\nFailures:\n');
    for (const r of failed) console.log(`- ${r.id} (${r.status}, ${r.calls ?? '?'} calls): ${r.fails.join(' | ')}`);
  }
  console.log('');
}
