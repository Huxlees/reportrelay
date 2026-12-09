import { existsSync } from 'node:fs';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('../', import.meta.url));
const local = fileURLToPath(new URL(process.platform === 'win32' ? '../.dotnet/dotnet.exe' : '../.dotnet/dotnet', import.meta.url));
const dotnet = existsSync(local) ? local : 'dotnet';
const child = spawn(dotnet, ['run', '--project', 'server', '--no-launch-profile', '--no-restore'], {
  cwd: root,
  stdio: 'inherit',
  env: { ...process.env, ASPNETCORE_URLS: process.env.ASPNETCORE_URLS ?? 'http://127.0.0.1:5077',
    Relay__OcrPath: fileURLToPath(new URL('recognize.mjs', import.meta.url)) },
});
for (const signal of ['SIGINT', 'SIGTERM']) process.on(signal, () => child.kill(signal));
child.on('exit', (code) => { process.exitCode = code ?? 1; });
