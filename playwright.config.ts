import { defineConfig } from '@playwright/test';
import { resolve } from 'node:path';

const port = process.env.RELAY_TEST_PORT ?? '5079';
const url = 'http://127.0.0.1:' + port;
export default defineConfig({
  testDir: 'tests',
  timeout: 60_000,
  workers: 1,
  reporter: 'list',
  use: {
    baseURL: url,
    channel: process.env.RELAY_BROWSER_CHANNEL,
    screenshot: 'only-on-failure',
    trace: 'retain-on-failure',
  },
  webServer: {
    command: 'npm run serve',
    url: url + '/health',
    env: {
      ASPNETCORE_URLS: url,
      Relay__DataPath: resolve('.data', 'tests-' + process.pid),
      Relay__SecureCookie: 'false',
      Relay__EnableHmisDemo: 'true',
      Relay__CatalogPath: resolve('tests', 'fixtures', 'catalog.tsv'),
    },
    timeout: 90_000,
    reuseExistingServer: false,
  },
});
