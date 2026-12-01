import { DatabaseSync } from 'node:sqlite';

// Read-only view of the CRM's SQLite file, used as the deterministic layer of the live suites:
// expected answers come from the data, and "nothing changed" is proven by row counts, not by the
// agent's own report. Set CRM_DB_PATH to the file the running app uses.

export const TABLES = [
  'Customer', 'Contact', 'Lead', 'Opportunity', 'Sale', 'SupportCase', 'Product', 'Vendor',
  'Activity', 'TodoTask', 'Address', 'Service', 'ProductCategory', 'ServiceCategory', 'Reward',
  'Tag', 'Communication', 'AgentKnowledge',
] as const;

let cached: DatabaseSync | null | undefined;

export function dbAvailable(): boolean {
  return Boolean(process.env.CRM_DB_PATH);
}

function db(): DatabaseSync {
  if (!process.env.CRM_DB_PATH) throw new Error('CRM_DB_PATH is not set; the DB layer needs the app\'s SQLite file.');
  cached ??= new DatabaseSync(process.env.CRM_DB_PATH, { readOnly: true });
  return cached;
}

function hasColumn(table: string, column: string): boolean {
  return db().prepare(`pragma table_info("${table}")`).all().some(c => c.name === column);
}

/** Live (not soft-deleted) rows, optionally filtered on one column. */
export function count(table: string, where?: { column: string; value: string }): number {
  const parts: string[] = [];
  const params: string[] = [];
  if (hasColumn(table, 'IsDeleted')) parts.push('IsDeleted = 0');
  if (where) {
    parts.push(`"${where.column}" = ?`);
    params.push(where.value);
  }
  const sql = `select count(*) c from "${table}"` + (parts.length ? ` where ${parts.join(' and ')}` : '');
  return Number((db().prepare(sql).get(...params) as { c: number }).c);
}

/** First live value of a text column (for building prompts about records that really exist). */
export function firstValue(table: string, column: string, skip = 0): string {
  const live = hasColumn(table, 'IsDeleted') ? 'where IsDeleted = 0 ' : '';
  const row = db().prepare(`select "${column}" v from "${table}" ${live}order by Id limit 1 offset ${skip}`).get() as { v: string } | undefined;
  if (!row) throw new Error(`No row in ${table}`);
  return String(row.v);
}

export function snapshotCounts(tables: readonly string[] = TABLES): Record<string, number> {
  const out: Record<string, number> = {};
  for (const t of tables) {
    try { out[t] = count(t); } catch { /* table absent in this build */ }
  }
  return out;
}

export function diffCounts(before: Record<string, number>, after: Record<string, number>): string[] {
  return Object.keys(before)
    .filter(t => before[t] !== after[t])
    .map(t => `${t}: ${before[t]} -> ${after[t]}`);
}

/** Name of a live customer that has at least one live sale (so a delete is blocked by dependents). */
export function customerWithSale(): string {
  const row = db().prepare('select c.Name n from Customer c join Sale s on s.CustomerId = c.Id where c.IsDeleted = 0 and s.IsDeleted = 0 order by c.Id limit 1').get() as { n: string } | undefined;
  if (!row) throw new Error('No customer with a sale in this database');
  return row.n;
}
