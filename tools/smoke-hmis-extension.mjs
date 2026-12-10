import { chromium, expect } from '@playwright/test';
import { resolve } from 'node:path';

const origin = process.env.RELAY_HMIS_DEMO_URL ?? 'http://127.0.0.1:5077';
const extension = resolve('extension');
const browser = await chromium.launchPersistentContext('', {
  channel: 'chromium',
  args: ['--disable-extensions-except=' + extension, '--load-extension=' + extension],
});
try {
  const page = await browser.newPage();
  await page.goto(origin);
  await page.getByRole('button', { name: 'Riverbend CBC' }).click();
  await expect(page.getByRole('heading', { name: 'Dev Mehta · CBC report' })).toBeVisible({ timeout: 20000 });
  const reportId = new URL(page.url()).hash.split('/').at(-1);
  const resultUrl = origin + '/api/hmis/demo/orders/' + reportId + '/result';
  expect((await page.request.get(resultUrl)).status()).toBe(404);

  await page.getByRole('checkbox', { name: /verified the patient/ }).check();
  await page.getByRole('button', { name: 'Approve report' }).click();
  await expect(page.getByRole('status')).toContainText('Report approved');
  const result = await page.request.get(resultUrl);
  expect(result.status()).toBe(200);
  expect(await result.json()).toMatchObject({ status: 'approved', patientId: 'RR-1002', orderId: reportId });
  const outside = await playwrightRequest();
  try {
    expect((await outside.get(resultUrl)).status()).toBe(401);
    await outside.post(origin + '/api/session', { headers: { 'X-ReportRelay': 'demo' } });
    expect((await outside.get(resultUrl)).status()).toBe(404);
  } finally {
    await outside.dispose();
  }

  await page.getByRole('link', { name: 'HMIS exchange' }).click();
  const opened = browser.waitForEvent('page');
  await page.getByRole('link', { name: 'Open in HMIS demo' }).click();
  const hmis = await opened;
  const fetch = hmis.getByRole('button', { name: 'Fill approved draft' })
    .and(hmis.locator('[data-report-relay-extension]'));
  const hgb = hmis.getByRole('textbox', { name: 'Hemoglobin (g/dL)' });
  const mcv = hmis.getByRole('textbox', { name: 'Mean corpuscular volume (fL)' });

  await hgb.fill('12.1');
  await fetch.click();
  await expect(hmis.getByText('An existing result conflicts')).toBeVisible();
  await expect(mcv).toHaveValue('');
  await hgb.clear();
  await fetch.click();
  await expect(hgb).toHaveValue('14.1');
  await expect(mcv).toHaveValue('90');
  await expect(hmis.getByText('Draft verified — awaiting staff save.')).toBeVisible();
  await hmis.reload();
  await expect(hgb).toHaveValue('');

  await fetch.click();
  await expect(hgb).toHaveValue('14.1');
  await hmis.getByRole('button', { name: 'Save test order' }).click();
  await hmis.reload();
  await expect(hmis.getByText('Previously saved test order loaded.')).toBeVisible();
  await expect(hgb).toHaveValue('14.1');
  await expect(mcv).toHaveValue('90');
  await fetch.click();
  await expect(hmis.getByText('Draft verified — awaiting staff save.')).toBeVisible();
  console.log('HMIS extension smoke passed: approval and workspace access, launch, conflict, fill, save and reopen.');
} finally {
  await browser.close();
}

async function playwrightRequest() {
  const { request } = await import('@playwright/test');
  return request.newContext();
}
