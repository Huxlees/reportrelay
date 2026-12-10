import { expect, test, type APIRequestContext } from '@playwright/test';

const headers = { 'X-ReportRelay': 'demo' };

async function approveSample(request: APIRequestContext, key: string) {
  expect(await request.post('/api/session', { headers })).toBeOK();
  const source = await request.post('/api/samples/' + key, { headers });
  expect(source.status(), await source.text()).toBe(201);
  const { report: draft } = await source.json();
  const { revision, patientId, reportDate, rows } = draft;
  const approved = await request.post('/api/reports/' + draft.id + '/approve', {
    headers, data: { revision, patientId, reportDate, rows, attested: true },
  });
  expect(approved.status(), await approved.text()).toBe(200);
  return (await approved.json()).report;
}

test('the three non-CBC sample images run through OCR, approval, and export', async ({ request }) => {
  const fixtures = [
    { key: 'thyroid', codes: ['TSH', 'FT4', 'FT3'], values: ['2.14', '1.23', '3.1'] },
    { key: 'lipid', codes: ['CHOL', 'HDL', 'LDL', 'TG'], values: ['182', '54', '106', '110'] },
    { key: 'glucose', codes: ['GLU_F', 'A1C'], values: ['94', '5.4'] },
  ];
  for (const fixture of fixtures) {
    const report = await approveSample(request, fixture.key);
    expect(report.rows.map((row: { code: string }) => row.code)).toEqual(fixture.codes);
    expect(report.rows.map((row: { value: string }) => row.value)).toEqual(fixture.values);
    const bundle = await request.get('/api/reports/' + report.id + '/export/fhir');
    expect(bundle).toBeOK();
    expect((await bundle.json()).entry).toHaveLength(fixture.codes.length + 1);
    expect((await request.post('/api/hmis/demo/orders/' + report.id + '/claim', {
      headers, data: { patientId: report.patientId, panelId: report.definition.id },
    })).status()).toBe(404);
  }
});

test('a fill job is scoped and single-claim, and its draft receipts are idempotent', async ({ page, playwright, baseURL }) => {
  const report = await approveSample(page.request, 'alternate');
  const claimUrl = '/api/hmis/demo/orders/' + report.id + '/claim';
  const data = { patientId: report.patientId, panelId: 'CBC' };
  const outsider = await playwright.request.newContext({ baseURL });
  try {
    expect((await outsider.post(claimUrl, { headers, data })).status()).toBe(401);
    expect(await outsider.post('/api/session', { headers })).toBeOK();
    expect((await outsider.post(claimUrl, { headers, data })).status()).toBe(404);
    expect((await page.request.post(claimUrl, { headers, data: { ...data, patientId: 'RR-1001' } })).status()).toBe(409);
    const responses = await Promise.all([0, 1].map(() => page.request.post(claimUrl, { headers, data })));
    expect(responses.map(response => response.status()).sort()).toEqual([200, 409]);
    const claim = await responses.find(response => response.ok())!.json();
    const receiptUrl = claimUrl.replace('/claim', '/attempts/' + claim.attemptId);
    expect(JSON.parse(claim.payload)).toMatchObject({ reportId: report.id, revision: report.revision, adapter: 'synthetic-cbc-v1' });
    expect(claim.payloadHash).toMatch(/^[a-f0-9]{64}$/);
    const receipt = { status: 'blocked', reason: 'context', fields: [] };
    expect((await outsider.put(receiptUrl, { headers, data: receipt })).status()).toBe(404);
    expect((await page.request.put(receiptUrl, { headers, data: receipt })).status()).toBe(204);
    expect((await page.request.put(receiptUrl, { headers, data: receipt })).status()).toBe(204);
    expect((await page.request.put(receiptUrl, { headers, data: { ...receipt, reason: 'mapping' } })).status()).toBe(409);
  } finally {
    await outsider.dispose();
  }
});

test('the draft stops on preflight and read-back problems, and only staff Save persists it', async ({ page }) => {
  const report = await approveSample(page.request, 'alternate');
  await page.goto('/#exchange');
  const [hmis] = await Promise.all([page.waitForEvent('popup'), page.getByRole('link', { name: 'Open in HMIS demo' }).click()]);
  const fill = hmis.getByRole('button', { name: 'Fill approved draft' });
  const wbc = hmis.getByRole('textbox', { name: 'White blood cells (K/UL)' });
  const hgb = hmis.getByRole('textbox', { name: 'Hemoglobin (g/dL)' });
  const hct = hmis.getByRole('textbox', { name: 'Hematocrit (%)' });

  await hgb.fill('14.0');
  await fill.click();
  await expect(hmis.getByText(/Fill blocked. An existing result conflicts/)).toBeVisible();
  await expect(wbc).toHaveValue('');
  await expect(hgb).toHaveValue('14.0');
  await hgb.clear();

  await hgb.evaluate(input => input.setAttribute('data-unit', 'g/L'));
  await fill.click();
  await expect(hmis.getByText(/Fill blocked. HGB or its destination unit needs review/)).toBeVisible();
  await expect(wbc).toHaveValue('');
  await hgb.evaluate(input => input.setAttribute('data-unit', 'g/dL'));

  await hgb.evaluate(input => input.addEventListener('change', () => {
    (input as HTMLInputElement).value = '14';
  }, { once: true }));
  await fill.click();
  await expect(hmis.getByText(/Partial fill.*HGB expected.*14\.1/)).toBeVisible();
  await expect(wbc).toHaveValue('11.8');
  await expect(hgb).toHaveValue('14');
  await expect(hct).toHaveValue('');
  const status = async () => (await (await page.request.get('/api/workspace')).json()).reports
    .find((item: { id: string }) => item.id === report.id).fillStatus;
  expect(await status()).toBe('partial_fill');

  await hmis.reload();
  await expect(wbc).toHaveValue('');
  await fill.click();
  await expect(hmis.getByText('Draft verified — awaiting staff save.')).toBeVisible();
  expect(await status()).toBe('draft_verified');
  await hmis.reload();
  await expect(hgb).toHaveValue('');
  await fill.click();
  await expect(hmis.getByText('Draft verified — awaiting staff save.')).toBeVisible();
  await hmis.getByRole('button', { name: 'Save test order' }).click();
  await hmis.reload();
  await expect(hmis.getByText('Previously saved test order loaded.')).toBeVisible();
  await expect(hgb).toHaveValue('14.1');
});
