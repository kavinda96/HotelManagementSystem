import test from 'node:test';
import assert from 'node:assert/strict';
import { prepareScopedUI } from './scoped-ui.mjs';

test('scoped runs rebuild and override inherited classic settings', () => {
  let builds = 0;
  const ui = { Orchid__Shell: 'false', Orchid__CalendarNavigation: 'false',
    ...prepareScopedUI(['--scoped'], () => builds++) };
  assert.equal(builds, 1);
  assert.equal(ui.Orchid__Shell, 'true');
  assert.equal(ui.Orchid__CalendarNavigation, 'true');
  assert.throws(() => prepareScopedUI(['--scoped'], () => { throw Error('failed build'); }), /failed build/);
});

test('only an explicit classic run disables Orchid and other suites stay unchanged', () => {
  const never = () => assert.fail('unexpected build');
  assert.equal(prepareScopedUI(['--scoped','--classic'], never).Orchid__Shell, 'false');
  assert.throws(() => prepareScopedUI(['--classic'], never), /requires/);
  for (const args of [[], ['--workload']]) assert.deepEqual(prepareScopedUI(args, never), {});
});
