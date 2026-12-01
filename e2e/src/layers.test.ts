import test from 'node:test';
import assert from 'node:assert/strict';
import { checkLayers, numberPattern, toPersianDigits, type Observed } from './layers.ts';
import { diffCounts } from './dbState.ts';

function observed(over: Partial<Observed['res']> = {}, rest: Partial<Observed> = {}): Observed {
  return {
    res: { status: 'Finished', answer: 'There are 12 customers.', statsLine: '2 calls', stats: { present: true, calls: 2 }, asked: [], allowed: [], denied: [], ...over },
    url: 'http://localhost:5025/customer',
    dbDiff: [],
    ...rest,
  };
}

test('numberPattern accepts Latin and Persian digits and rejects longer numbers', () => {
  assert.match('There are 12 customers', numberPattern(12));
  assert.match('تعداد مشتریان ' + toPersianDigits(12) + ' است', numberPattern(12));
  assert.doesNotMatch('There are 112 customers', numberPattern(12));
  assert.doesNotMatch('There are 1,200 customers', numberPattern(200));
  assert.doesNotMatch('There are 12.5 customers', numberPattern(5));
});

test('a right answer passes every layer', () => {
  const fails = checkLayers({ maxCalls: 5, answerMatches: [numberPattern(12)], dbUnchanged: true }, observed());
  assert.deepEqual(fails, []);
});

// Negative controls: each layer must be able to fail, otherwise a green run proves nothing.
test('negative control: a wrong expected count fails layer 1', () => {
  const fails = checkLayers({ answerMatches: [numberPattern(13)] }, observed());
  assert.equal(fails.length, 1);
  assert.match(fails[0], /^\[L1 answer\]/);
});

test('negative control: too many model calls fails layer 2', () => {
  const fails = checkLayers({ maxCalls: 1 }, observed());
  assert.match(fails[0], /^\[L2 calls\]/);
});

test('negative control: a changed row count fails the unchanged check, and no database fails it too', () => {
  assert.match(checkLayers({ dbUnchanged: true }, observed({}, { dbDiff: ['Customer: 12 -> 11'] }))[0], /rows changed/);
  assert.match(checkLayers({ dbUnchanged: true }, observed({}, { dbDiff: null }))[0], /no database/);
});

test('negative control: an errored or empty run (agent off) fails status and answer checks', () => {
  const off = observed({ status: 'Error', answer: '', error: 'Agent is disabled' });
  const fails = checkLayers({ minAnswerLength: 20, answerMatches: [numberPattern(12)] }, off);
  assert.ok(fails.some(f => f.startsWith('[L2 status]')));
  assert.ok(fails.some(f => f.startsWith('[L1 answer]')));
});

test('url expectations are checked against the final page', () => {
  assert.deepEqual(checkLayers({ urlMatches: /\/customer$/ }, observed()), []);
  assert.match(checkLayers({ urlMatches: /\/lead$/ }, observed())[0], /^\[L2 state\]/);
  assert.match(checkLayers({ urlNotMatches: /customer/ }, observed())[0], /^\[L2 state\]/);
});

test('diffCounts lists only the tables that changed', () => {
  assert.deepEqual(diffCounts({ Customer: 12, Lead: 15 }, { Customer: 12, Lead: 14 }), ['Lead: 15 -> 14']);
});
