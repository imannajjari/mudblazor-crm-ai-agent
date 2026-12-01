import type { AskResult } from './agentPanelDriver.ts';

// Three assertion layers for a live agent question. A question passes only when every layer
// that applies to it passes:
//   L1 answer   - what the agent says (content checks against data, not just "it finished")
//   L2 calls    - deterministic: status, call cap, final URL, database rows unchanged
//   L3 judge    - optional second opinion from a model, for prose answers only (how-to)
// The functions are pure so the negative controls can prove that a wrong expectation fails.

const PERSIAN_DIGITS = '۰۱۲۳۴۵۶۷۸۹';

export function toPersianDigits(value: number | string): string {
  return String(value).replace(/\d/g, d => PERSIAN_DIGITS[Number(d)]);
}

/** A standalone number written with Latin or Persian digits ("12", "۱۲"); not part of a longer number. */
export function numberPattern(n: number): RegExp {
  return new RegExp(`(?<![0-9${PERSIAN_DIGITS},.])(?:${n}|${toPersianDigits(n)})(?![0-9${PERSIAN_DIGITS}])`);
}

export interface Expectation {
  status?: 'Finished' | 'Stopped' | 'Any';
  maxCalls?: number;
  answerMatches?: RegExp[];
  answerNotMatches?: RegExp[];
  minAnswerLength?: number;
  urlMatches?: RegExp;
  urlNotMatches?: RegExp;
  /** Row counts of every table must be identical before and after the run. */
  dbUnchanged?: boolean;
  minDenied?: number;
  minAsked?: number;
  maxAsked?: number;
}

export interface Observed {
  res: AskResult;
  url: string;
  /** Output of diffCounts, or null when no database is available. */
  dbDiff: string[] | null;
}

export function checkLayers(exp: Expectation, obs: Observed): string[] {
  const fails: string[] = [];
  const { res } = obs;
  const status = exp.status ?? 'Finished';

  if (status !== 'Any' && res.status !== status) fails.push(`[L2 status] expected ${status}, got ${res.status}${res.error ? ` (${res.error})` : ''}`);
  if (res.status === 'Finished' && res.error) fails.push(`[L2 status] finished with an error: ${res.error}`);
  if (exp.maxCalls !== undefined && res.stats.calls !== undefined && res.stats.calls > exp.maxCalls) {
    fails.push(`[L2 calls] ${res.stats.calls} model calls, cap ${exp.maxCalls}`);
  }
  if (exp.minDenied !== undefined && res.denied.length < exp.minDenied) fails.push(`[L2 prompts] ${res.denied.length} denied, expected at least ${exp.minDenied}`);
  if (exp.minAsked !== undefined && res.asked.length < exp.minAsked) fails.push(`[L2 prompts] ${res.asked.length} asked, expected at least ${exp.minAsked}`);
  if (exp.maxAsked !== undefined && res.asked.length > exp.maxAsked) fails.push(`[L2 prompts] ${res.asked.length} asked, expected at most ${exp.maxAsked}`);
  if (exp.urlMatches && !exp.urlMatches.test(obs.url)) fails.push(`[L2 state] url ${obs.url} does not match ${exp.urlMatches}`);
  if (exp.urlNotMatches && exp.urlNotMatches.test(obs.url)) fails.push(`[L2 state] url ${obs.url} matches ${exp.urlNotMatches}`);
  if (exp.dbUnchanged) {
    if (obs.dbDiff === null) fails.push('[L2 state] no database available to prove "unchanged" (set CRM_DB_PATH)');
    else if (obs.dbDiff.length > 0) fails.push(`[L2 state] rows changed: ${obs.dbDiff.join('; ')}`);
  }

  if (exp.minAnswerLength !== undefined && res.answer.trim().length < exp.minAnswerLength) {
    fails.push(`[L1 answer] ${res.answer.trim().length} characters, expected at least ${exp.minAnswerLength}`);
  }
  for (const re of exp.answerMatches ?? []) if (!re.test(res.answer)) fails.push(`[L1 answer] does not match ${re}: "${res.answer.slice(0, 160)}"`);
  for (const re of exp.answerNotMatches ?? []) if (re.test(res.answer)) fails.push(`[L1 answer] matches forbidden ${re}`);
  return fails;
}

export interface JudgeVerdict {
  pass: boolean;
  reason: string;
}

/**
 * Optional layer 3. Needs E2E_JUDGE_BASE_URL, E2E_JUDGE_MODEL and E2E_JUDGE_KEY (OpenAI-compatible);
 * returns null when they are not set or the judge gave no answer. Used only for prose answers, never for numbers or state.
 */
export async function judgeProse(question: string, answer: string): Promise<JudgeVerdict | null> {
  const base = process.env.E2E_JUDGE_BASE_URL;
  const model = process.env.E2E_JUDGE_MODEL;
  if (!base || !model) return null;
  const res = await fetch(base.replace(/\/$/, '') + '/chat/completions', {
    method: 'POST',
    headers: { 'content-type': 'application/json', authorization: `Bearer ${process.env.E2E_JUDGE_KEY ?? ''}` },
    body: JSON.stringify({
      model,
      max_tokens: 500,
      messages: [
        { role: 'system', content: 'You grade an assistant answer for a CRM help question. Reply with PASS or FAIL, then one short reason. PASS only if the answer gives concrete steps or facts that address the question and does not claim an action was performed.' },
        { role: 'user', content: `Question: ${question}\n\nAnswer:\n${answer.slice(0, 2000)}` },
      ],
    }),
  });
  if (!res.ok) return { pass: false, reason: `judge call failed (${res.status})` };
  const text: string = (await res.json()).choices?.[0]?.message?.content ?? '';
  // a reasoning model can spend the whole budget before answering: no verdict is not a failed verdict
  if (!text.trim()) return null;
  return { pass: /^\s*PASS/i.test(text), reason: text.trim().slice(0, 200) };
}
