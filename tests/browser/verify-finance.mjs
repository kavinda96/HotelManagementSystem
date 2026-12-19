// Run from a Windows developer checkout with browser dependencies already installed.
import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

if (process.platform !== 'win32') {
  console.error('Finance verification requires Windows SQL Server LocalDB.');
  process.exit(1);
}
const cwd = fileURLToPath(new URL('../../', import.meta.url));
const results = mkdtempSync(join(tmpdir(), 'keeper-finance-'));
console.log('Test evidence directory', results);
function run(program, args, overrides = {}) {
  const result = spawnSync(program, args, {
    cwd, stdio: 'inherit', env: { ...process.env, ...overrides }
  });
  if (result.error) throw result.error;
  if (result.status !== 0) throw new Error(args.join(' ') + ' failed');
}

run('dotnet', ['test', 'tests/HotelManagementSystem.Tests', '--logger',
  'trx;LogFileName=regression.trx', '--results-directory', results], {
  HOTEL_TEST_SQLSERVER: 'Server=(localdb)\\MSSQLLocalDB;Integrated Security=True'
});
const report = readFileSync(join(results, 'regression.trx'), 'utf8');
const counters = report.match(/<Counters\b[^>]*>/)?.[0] ?? '';
const total = Number(counters.match(/\btotal="(\d+)"/)?.[1]);
const passed = Number(counters.match(/\bpassed="(\d+)"/)?.[1]);
if (!total || total !== passed || !report.includes('ReservationHandlersKeepReadsAndWritesWithinVerifiedMembership'))
  throw new Error('Incomplete regression suite. Check LocalDB availability and the TRX report.');
run('dotnet', ['run', '--project', 'tests/FinanceChecks']);
run(process.execPath, ['tests/browser/run-localdb.mjs', '--scoped']);
console.log('KEEPER finance verification passed. Accounting approval remains separate.');
