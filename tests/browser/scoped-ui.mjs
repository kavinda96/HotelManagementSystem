import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

export function prepareScopedUI(args, build = buildOrchid) {
  const classic = args.includes('--classic');
  if (classic && !args.includes('--scoped')) throw new Error('--classic requires --scoped');
  if (!args.includes('--scoped')) return {};
  if (!classic) build();
  const enabled = String(!classic);
  return { Orchid__Shell: enabled, Orchid__CalendarNavigation: enabled };
}

function buildOrchid() {
  const windows = process.platform === 'win32';
  const result = spawnSync(windows ? 'cmd.exe' : 'npm',
    windows ? ['/d', '/c', 'npm.cmd run build'] : ['run', 'build'], {
      cwd: fileURLToPath(new URL('../../orchid/', import.meta.url)),
      stdio: 'inherit'
    });
  if (result.error) throw result.error;
  if (result.status !== 0)
    throw new Error('Orchid build failed. Check dependencies with npm.cmd --prefix orchid ci from the repository root.');
}
