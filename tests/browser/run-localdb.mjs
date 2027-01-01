import { randomBytes, randomUUID } from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { cpSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join } from 'node:path';
import { createServer } from 'node:net';
import { fileURLToPath } from 'node:url';

if (process.platform !== 'win32') {
  console.error('The LocalDB browser runner requires Windows and SQL Server Express LocalDB.');
  process.exit(1);
}

const source = fileURLToPath(new URL('../../RazorPagesMovie/', import.meta.url));
const workload = process.argv.includes('--workload');
const scoped = workload || process.argv.includes('--scoped');
if (workload && process.argv.length !== 3) throw new Error('Run --workload alone.');
const database = `${scoped ? 'HotelPhase05Tenancy' : 'HotelBrowserSmoke'}_${randomUUID().replaceAll('-', '')}`;
const password = () => `Aa1!${randomBytes(18).toString('hex')}`;
const listener = createServer();
await new Promise((resolve, reject) => {
  listener.once('error', reject);
  listener.listen(0, '127.0.0.1', resolve);
});
const url = `http://127.0.0.1:${listener.address().port}`;
await new Promise((resolve, reject) => listener.close(error => error ? reject(error) : resolve()));

const work = mkdtempSync(join(tmpdir(), 'hotel-browser-'));
const app = join(work, 'RazorPagesMovie');
const env = {
  ...process.env,
  ASPNETCORE_ENVIRONMENT: 'Development',
  DOTNET_ENVIRONMENT: 'Development',
  ASPNETCORE_HTTPS_PORT: '',
  ConnectionStrings__RazorPagesMovieContext: `Server=(localdb)\\MSSQLLocalDB;Database=${database};Integrated Security=True;MultipleActiveResultSets=True`,
  Finance__AllowOpening: 'false',
  EmailSettings__Enabled: 'false',
  ExchangeRates__Enabled: 'false',
  DevelopmentSetup__Enabled: 'false',
  DevelopmentSetup__SeedDemoData: String(!scoped),
  PropertyScope__ReservationsEnabled: 'false',
  DevelopmentSetup__AdminEmail: 'smoke-admin@example.invalid',
  DevelopmentSetup__AdminPassword: password(),
  HOTEL_BROWSER_STAFF_PASSWORD: password(),
  HOTEL_BROWSER_URL: url,
  HOTEL_BROWSER_APP: app,
};

function run(command, args, cwd = app) {
  const result = spawnSync(command, args, { cwd, env, stdio: 'inherit' });
  if (result.error) throw result.error;
  if (result.status !== 0) throw new Error(`${command} exited with status ${result.status}.`);
}

let attemptedMigration = false;
try {
  cpSync(fileURLToPath(new URL('../../global.json', import.meta.url)), join(work, 'global.json'));
  cpSync(source, app, {
    recursive: true,
    filter: path => !['bin', 'obj', 'App_Data', 'appsettings.Development.json'].includes(basename(path)),
  });
  run('sqllocaldb', ['start', 'MSSQLLocalDB']);
  run('dotnet', ['build']);
  run('dotnet', ['tool', 'restore']);
  if (workload) run('dotnet', ['ef','migrations','script','--idempotent','--no-build','--output',join(work,'review.sql')]);
  attemptedMigration = true;
  run('dotnet', ['ef', 'database', 'update', '--no-build', '--connection', env.ConnectionStrings__RazorPagesMovieContext]);
  run('dotnet', ['run', '--no-build', '--no-launch-profile', '--', '--DevelopmentSetup:Enabled=true']);
  if (scoped) {
    run('powershell.exe', ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'RemoteSigned', '-File',
      fileURLToPath(new URL('./seed-scope.ps1', import.meta.url)), database]);
  }
  if (workload) run('powershell.exe', ['-NoProfile','-NonInteractive', '-ExecutionPolicy', 'RemoteSigned', '-File',
    fileURLToPath(new URL('./recover-localdb.ps1', import.meta.url)), database]);
  // Only the scoped browser host may open books. EF, seeding and cleanup run unscoped.
  const browserEnv = {
    ...env,
    PropertyScope__ReservationsEnabled: String(scoped),
    Direct__Simulator: String(scoped && !workload),
    Finance__AllowOpening: String(scoped && !workload),
  };
  // --no-launch-profile skips the Visual Studio defaults. Keep the browser
  // assertions and the disposable server on the same explicitly selected UI.
  if (scoped && !workload) {
    const shell = (env.Orchid__Shell ?? 'true').toLowerCase();
    if (!['true', 'false'].includes(shell)) throw new Error('Set Orchid__Shell to true or false.');
    browserEnv.Orchid__Shell = shell;
    browserEnv.Orchid__CalendarNavigation ??= shell;
    console.log('Scoped browser UI requested:', shell === 'true' ? 'Orchid' : 'classic');
  }
  browserEnv.KEEPER_WORKLOAD_DB = workload ? database : '';
  browserEnv.KEEPER_ACCESS_FIXTURE = scoped && !workload ? database : "";
  delete browserEnv.DevelopmentSetup__AdminPassword;
  browserEnv.HOTEL_BROWSER_ADMIN_PASSWORD = env.DevelopmentSetup__AdminPassword;
  const cli = fileURLToPath(new URL('./node_modules/@playwright/test/cli.js', import.meta.url));
  const result = spawnSync(process.execPath, [cli, 'test', ...process.argv.slice(2).filter(arg => arg !== '--scoped' && arg !== '--workload')], {
    env: browserEnv, cwd: fileURLToPath(new URL('./', import.meta.url)), stdio: 'inherit',
  });
  if (result.error) throw result.error;
  process.exitCode = result.status ?? 1;
  if (result.status === 0) {
    const audit = spawnSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', `
      $ErrorActionPreference='Stop'
      [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
      $db=[System.Data.SqlClient.SqlConnection]::new($env:ConnectionStrings__RazorPagesMovieContext)
      try {
        $db.Open()
        $cmd=$db.CreateCommand()
        $cmd.CommandText='SELECT Document FROM dbo.AuditEvents ORDER BY Id'
        $rows=$cmd.ExecuteReader()
        while ($rows.Read()) { [Console]::WriteLine($rows.GetString(0)) }
      } finally { $db.Dispose() }
    `], { env: browserEnv, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 });
    if (audit.status !== 0) throw new Error('Failed to read SQL audit records.');
    const lines = audit.stdout.trim().split(/\r?\n/);
    const forbidden = [browserEnv.HOTEL_BROWSER_ADMIN_PASSWORD, browserEnv.HOTEL_BROWSER_STAFF_PASSWORD,
      'smoke-admin@example.invalid', 'Browser Cancellation Guest'];
    if (lines.some(line => forbidden.some(value => line.includes(value))))
      throw new Error('Audit redaction failed.');
    const events = lines.map(line => JSON.parse(line));
    const change = events.find(e => e.action === 'pending.Added' && e.resource.startsWith('Reservations/')
      && e.actor && (!scoped || (e.tenant && e.hotel)));
    if (!change || !['request', 'handler', 'save.completed', 'response'].every(action =>
      events.some(e => e.correlation === change.correlation && e.action === action)))
      throw new Error('Missing correlated reservation audit events.');
    console.log('Reservation audit correlation and redaction passed.');
  }
} catch (error) {
  console.error(error.message);
  process.exitCode = 1;
} finally {
  if (attemptedMigration) {
    try {
      run('dotnet', ['ef', 'database', 'drop', '--no-build', '--force']);
    } catch {
      console.error(`Automatic cleanup failed for the disposable database ${database}.`);
      process.exitCode = 1;
    }
  }
  rmSync(work, { recursive: true, force: true });
  if (workload) console.log(process.exitCode === 0
    ? 'KEEPER workload passed. Results in tests/browser/test-results/*/workload.json'
    : 'KEEPER workload failed. Check the first error above.');
}
