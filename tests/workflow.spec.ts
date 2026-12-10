import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import { readFile } from 'node:fs/promises';

const headers = { 'X-ReportRelay': 'demo' };
const fixture = async (name: string) => ({ name, mimeType: 'image/png', buffer: await readFile('fixtures/' + name) });
const start = async (request: APIRequestContext) => expect(await request.post('/api/session', { headers })).toBeOK();
const values = (report: { rows: { value: string }[] }) => report.rows.map(row => row.value);

async function sample(request: APIRequestContext, key: string) {
  const response = await request.post('/api/samples/' + key, { headers });
  expect(response.status(), await response.text()).toBe(201);
  return (await response.json()).report;
}

const review = (report: { revision: number; patientId: string; reportDate: string; rows: unknown[] }, attested = true) => ({
  revision: report.revision, patientId: report.patientId, reportDate: report.reportDate, rows: report.rows, attested,
});

test('a configured panel supports OCR, mixed result review, and approved HMIS exports', async ({ page, request }) => {
  await page.goto('/');
  await page.getByRole('button', { name: 'Upload a photo' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('combobox', { name: 'Patient' }).selectOption('RR-1001');
  await dialog.getByRole('searchbox').fill('mixed panel');
  await dialog.getByText('1 matching catalog entries').waitFor();
  await dialog.getByRole('combobox', { name: 'Report type' }).selectOption({ label: 'Synthetic mixed panel · DEMO · Demo template' });
  const sharp = (await import('sharp')).default;
  const extra = Buffer.from(`<svg xmlns="http://www.w3.org/2000/svg" width="1250" height="200">
    <rect width="1250" height="200" fill="white"/>
    <g font-family="sans-serif" font-size="32">
      <text x="100" y="45">Appearance    Clear</text>
      <text x="100" y="101">Index    &lt;1.2</text>
      <text x="100" y="157">Comment    Reviewed on source</text>
    </g>
  </svg>`);
  const buffer = await sharp('fixtures/northstar-cbc.png').extend({ bottom: 200, top: 0, left: 0, right: 0, background: 'white' })
    .composite([{ input: extra, top: 1120, left: 0 }]).png().toBuffer();
  await dialog.getByLabel('Report image').setInputFiles({ name: 'synthetic-mixed-panel.png', mimeType: 'image/png', buffer });
  await dialog.getByRole('checkbox').check();
  await dialog.getByRole('button', { name: 'Upload and extract' }).click();
  await expect(page.getByRole('heading', { name: /Synthetic mixed panel report/ })).toBeVisible({ timeout: 35_000 });
  const path = '/api/reports/' + new URL(page.url()).hash.split('/').at(-1);
  await expect(page.getByRole('columnheader', { name: 'Cell counts' })).toBeVisible();
  await expect(page.getByRole('columnheader', { name: 'Microscopy' })).toBeVisible();
  await expect(page.getByRole('textbox', { name: 'WBC value' })).toHaveValue('7.2');
  await expect(page.getByRole('textbox', { name: 'PLT value' })).toHaveValue('252');
  await expect(page.getByRole('textbox', { name: 'Comment value' })).toHaveCount(2);
  const cookies = await page.context().cookies();
  const auth = { ...headers, Cookie: cookies.map(cookie => `${cookie.name}=${cookie.value}`).join('; ') };
  const response = await request.get(path, { headers: auth });
  expect(response.status(), await response.text()).toBe(200);
  const { report: draft } = await response.json();
  expect(draft.definition.fields).toHaveLength(6);
  expect(draft.extracted.rows[2]).toMatchObject({ value: '', range: '' });
  expect(draft.extracted.rows[3]).toMatchObject({ value: '<1.2', range: '' });
  expect(new Set(draft.rows.map((row: { code: string }) => row.code)).size).toBe(6);
  expect((await request.post(path + '/approve', { headers: auth, data: review(draft) })).status()).toBe(400);
  const empty = { ...draft, rows: draft.rows.map((row: object) => ({ ...row, omitted: true })) };
  expect((await request.post(path + '/approve', { headers: auth, data: review(empty) })).status()).toBe(400);

  await page.getByRole('textbox', { name: 'Appearance value' }).fill('Clear');
  await expect(page.getByRole('textbox', { name: 'Index value' })).toHaveValue('<1.2');
  await page.getByRole('textbox', { name: 'Comment value' }).first().fill('Reviewed on source');
  await page.getByRole('checkbox', { name: 'Comment not on report' }).last().check();
  await page.getByRole('checkbox', { name: /I verified/ }).check();
  await page.getByRole('button', { name: 'Approve report' }).click();
  await expect(page.getByRole('link', { name: 'FHIR R4' })).toBeVisible();
  const csv = await (await request.get(path + '/export/csv', { headers: auth })).text();
  expect(csv.trim().split('\n')).toHaveLength(6);
  expect(csv).toContain('"Appearance","Clear",""');
  const bundle = await (await request.get(path + '/export/fhir', { headers: auth })).json();
  expect(bundle.entry).toHaveLength(6);
  expect(bundle.entry[0].resource.code.text).toContain('Synthetic mixed panel');
  expect(bundle.entry[1].resource.code.coding[0].code).toBe(draft.rows[0].code);
  expect(bundle.entry[3].resource).toMatchObject({ code: { text: 'Appearance' }, valueString: 'Clear' });
  expect(bundle.entry[4].resource).toMatchObject({ code: { text: 'Index' }, valueQuantity: { value: 1.2, comparator: '<' } });
  expect(bundle.entry[4].resource).not.toHaveProperty('interpretation');
  await page.getByRole('link', { name: 'Patient timeline' }).click();
  await page.getByRole('searchbox').fill('Appearance');
  await expect(page.getByText('Clear', { exact: true })).toBeVisible();
});

test('real OCR drafts the two layouts and retains an obscured value as missing', async ({ request }) => {
  await start(request);
  const standard = await sample(request, 'clear');
  const alternate = await sample(request, 'alternate');
  const obscured = await sample(request, 'obscured');
  expect(standard.extracted.text).toContain('NORTHSTAR');
  expect(standard.reportDate).toBe('2026-08-24');
  expect(alternate.reportDate).toBe('2026-08-25');
  expect(values(standard)).toEqual(['7.2', '4.55', '13.4', '40.5', '89', '252']);
  expect(values(alternate)).toEqual(['11.8', '4.72', '14.1', '42.4', '90', '278']);
  expect(alternate.rows.map((row: { unit: string }) => row.unit)).toEqual(['K/UL', 'M/UL', 'g/dL', '%', 'fL', 'K/UL']);
  expect(values(obscured)).toEqual(['7.2', '4.55', '13.4', '40.5', '89', '']);
  const res = await request.post('/api/reports/' + obscured.id + '/approve', { headers, data: review(obscured) });
  expect(res.status()).toBe(400);
  expect(await res.json()).toMatchObject({ detail: expect.stringContaining('legible numeric value') });
  const duplicate = await request.post('/api/samples/clear', { headers });
  expect(await duplicate.json()).toMatchObject({ existing: true, report: { id: standard.id } });
});

test('background OCR can be polled and only its workspace can read the result', async ({ request, playwright, baseURL }) => {
  await start(request);
  const queued = await request.post('/api/samples/alternate', { headers: { ...headers, Prefer: 'respond-async' } });
  expect(queued.status()).toBe(202);
  const { jobId } = await queued.json();
  const path = '/api/ocr/' + jobId;
  expect(queued.headers().location).toBe(path);
  const other = await playwright.request.newContext({ baseURL });
  try {
    await start(other);
    expect((await other.get(path)).status()).toBe(404);
  } finally { await other.dispose(); }
  await expect.poll(async () => (await request.get(path)).status(), { timeout: 25_000 }).toBe(201);
  const completed = await (await request.get(path)).json();
  expect(completed.report.rows[0].value).toBe('11.8');
  expect(completed.report.status).toBe('needs_review');
});

test('approval is atomic, scoped, and exports reference-compatible results', async ({ request, playwright, baseURL }) => {
  await start(request);
  const report = await sample(request, 'alternate');
  const path = '/api/reports/' + report.id;
  expect((await request.get(path + '/export/csv')).status()).toBe(404);
  expect((await request.post(path + '/approve', { headers, data: review(report, false) })).status()).toBe(400);
  expect((await request.put(path, { data: review(report) })).status()).toBe(403);
  const malformedUnit = { ...report, rows: report.rows.map((row: { code: string; unit: string }) =>
    row.code === 'WBC' ? { ...row, unit: '1073/uL' } : row) };
  expect((await request.post(path + '/approve', { headers, data: review(malformedUnit) })).status()).toBe(400);

  report.rows[1].rangeUnit = 'unmatched';
  report.rows[2].value = '12.0';
  report.rows[3].value = '35.9';
  report.rows[5].range = 'reviewed on source';
  report.rows[4].range = '=1+1'; // Spreadsheet exports must neutralize formula-like strings.
  const save = await request.put(path, { headers, data: review(report) });
  expect(save.status(), await save.text()).toBe(200);
  const draft = (await save.json()).report;
  expect(draft.extracted.rows[2].value).toBe('14.1');
  expect((await request.post(path + '/approve', { headers, data: review(report) })).status()).toBe(409);
  const outcomes = await Promise.all([1, 2].map(() => request.post(path + '/approve', { headers, data: review(draft) })));
  expect(outcomes.map(res => res.status()).sort()).toEqual([200, 409]);
  const approval = await outcomes.find(res => res.ok())!.json();
  expect(approval.flags).toEqual(['Above', 'Unavailable', 'Within', 'Below', 'Unavailable', 'Unavailable']);
  expect((await request.put(path, { headers, data: review(approval.report) })).status()).toBe(409);
  const csv = await (await request.get(path + '/export/csv')).text();
  expect(csv.trim().split('\n')).toHaveLength(7);
  expect(csv).toContain('"RR-1002"');
  expect(csv).toContain('"\'=1+1"');
  const bundle = await (await request.get(path + '/export/fhir')).json();
  expect(bundle.type).toBe('collection');
  expect(bundle.entry).toHaveLength(7);
  const diagnostic = bundle.entry[0].resource;
  expect(diagnostic.subject.identifier.value).toBe('RR-1002');
  expect(diagnostic.result.map((entry: { reference: string }) => entry.reference)).toEqual(bundle.entry.slice(1).map((entry: { fullUrl: string }) => entry.fullUrl));
  expect(Buffer.from(diagnostic.presentedForm[0].data, 'base64')).toEqual(await readFile('fixtures/riverbend-cbc.png'));
  const second = await playwright.request.newContext({ baseURL });
  try {
    await start(second);
    for (const suffix of ['', '/sources/1', '/export/fhir']) expect((await second.get(path + suffix)).status()).toBe(404);
  } finally { await second.dispose(); }
});

test('validates uploads, replaces a source and keeps the previous image and OCR', async ({ request }) => {
  await start(request);
  const invalid = { name: 'broken.png', mimeType: 'image/png', buffer: Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]) };
  const upload = (image: typeof invalid, synthetic = 'true') => request.post('/api/reports', {
    headers, multipart: { patientId: 'RR-1001', synthetic, image }
  });
  expect((await upload(invalid)).status()).toBe(400);
  expect((await upload(await fixture('northstar-cbc.png'), 'false')).status()).toBe(400);
  const report = await sample(request, 'obscured');
  const path = '/api/reports/' + report.id;
  const replaced = await request.post(path + '/replace', {
    headers, multipart: { image: await fixture('northstar-cbc.png'), revision: String(report.revision), synthetic: 'true' }
  });
  expect(replaced.status(), await replaced.text()).toBe(200);
  const revised = (await replaced.json()).report;
  expect(revised.revision).toBe(2);
  expect(revised.sources[0].ocrText).toBe(report.extracted.text);
  expect(revised.rows[5].value).toBe('252');
  expect(await (await request.get(path + '/sources/1')).body()).toEqual(await readFile('fixtures/northstar-obscured.png'));
  const rejected = await request.post(path + '/reject', { headers, data: { revision: 2, reason: 'Synthetic duplicate intake.' } });
  expect(rejected.status()).toBe(200);
  expect((await rejected.json()).report.status).toBe('rejected');
  expect((await request.get(path + '/export/fhir')).status()).toBe(404);
  expect((await request.delete('/api/reports', { headers })).status()).toBe(204);
  expect((await request.get(path + '/sources/1')).status()).toBe(404);
});

test('recovers from blank OCR without synthesizing test values', async ({ request }) => {
  await start(request);
  // The image has valid dimensions and a legible page surface, with no text to recognize.
  const sharp = (await import('sharp')).default;
  const buffer = await sharp({ create: { width: 400, height: 400, channels: 3, background: '#ffffff' } }).png().toBuffer();
  const response = await request.post('/api/reports', {
    headers, multipart: { patientId: 'RR-1003', synthetic: 'true', image: { name: 'blank.png', mimeType: 'image/png', buffer } }
  });
  expect(response.status()).toBe(201);
  const report = (await response.json()).report;
  expect(report.status).toBe('extraction_failed');
  const retry = await request.post('/api/reports/' + report.id + '/retry', { headers, data: { revision: 1 } });
  expect(retry.status()).toBe(200);
  expect((await retry.json()).report).toMatchObject({ status: 'extraction_failed', revision: 2 });
  expect(values(report)).toEqual(['', '', '', '', '', '']);
});

test('reviewer approves a sampled report, searches its patient and downloads CSV', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByRole('heading', { name: 'Lab report intake' })).toBeVisible();
  await page.route('**/api/samples/alternate', route => route.fulfill({ status: 401, json: { detail: 'Workspace expired.' } }), { times: 1 });
  await page.route('**/api/ocr/*', route => route.abort('failed'), { times: 1 });
  await page.getByRole('button', { name: 'Riverbend CBC' }).click();
  await expect(page.getByRole('heading', { name: 'Dev Mehta · CBC report' })).toBeVisible({ timeout: 12_000 });
  await expect(page.getByAltText('Synthetic CBC source, version 1')).toBeVisible();
  await expect(page.getByLabel('WBC value')).toHaveValue('11.8');
  await page.getByRole('checkbox', { name: /verified the patient/ }).check();
  await page.getByRole('button', { name: 'Approve report' }).click();
  await expect(page.getByRole('status')).toContainText('Report approved');
  await page.getByRole('link', { name: 'Patient timeline' }).click();
  await page.getByRole('searchbox').fill('white blood cells');
  await expect(page.getByRole('heading', { name: 'Dev Mehta · RR-1002' })).toBeVisible();
  await expect(page.getByText('Above', { exact: true })).toBeVisible();
  await page.getByRole('link', { name: 'HMIS exchange' }).click();
  const downloaded = page.waitForEvent('download');
  await page.getByRole('link', { name: 'CSV', exact: true }).click();
  expect((await downloaded).suggestedFilename()).toMatch(/^reportrelay-.*\.csv$/);
});

test('mobile layout supports the intake dialog and navigation', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto('/');
  await page.getByRole('button', { name: 'New report' }).click();
  await expect(page.getByRole('dialog')).toBeVisible();
  await page.getByRole('combobox', { name: 'Patient', exact: true }).selectOption('RR-1001');
  await page.getByRole('combobox', { name: 'Report type' }).selectOption('cbc');
  await page.getByLabel('Report image').setInputFiles('fixtures/northstar-cbc.png');
  await page.getByRole('checkbox', { name: /synthetic information only/ }).check();
  await page.getByRole('button', { name: 'Upload and extract' }).click();
  await expect(page.getByRole('heading', { name: 'Aanya Rao · CBC report' })).toBeVisible();
  await expect(page.getByLabel('PLT value')).toHaveValue('252');
  await horizontalFit(page);
  await page.setViewportSize({ width: 320, height: 844 });
  await horizontalFit(page);
  await page.getByRole('button', { name: 'Open navigation' }).click();
  await page.getByRole('link', { name: 'Report inbox' }).first().click();
  await expect(page.getByRole('heading', { name: 'Report inbox' })).toBeVisible();
  await horizontalFit(page);
});

async function horizontalFit(page: Page) {
  const size = await page.evaluate(() => ({
    viewport: innerWidth,
    document: document.documentElement.scrollWidth,
  }));
  expect(size.document, 'Horizontal scrolling should be confined to the results table').toBeLessThanOrEqual(size.viewport);
}
