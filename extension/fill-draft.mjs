import { FillGuardError, planResultFill, sameOrder } from './result-fill.mjs';

const verified = 'Draft verified — awaiting staff save.';
const adapter = 'synthetic-cbc-v1';

async function send(path, method, body) {
  const response = await fetch(path, {
    method,
    body: JSON.stringify(body),
    headers: { 'Content-Type': 'application/json', 'X-ReportRelay': 'demo' },
    cache: 'no-store',
    signal: AbortSignal.timeout(8000),
  });
  if (response.status === 401) throw new Error('Open the order from your active ReportRelay workspace.');
  if (!response.ok) {
    const problem = await response.json().catch(() => null);
    throw new Error(problem?.detail ?? 'The draft request could not be completed.');
  }
  return response.status === 204 ? null : response.json();
}

async function verifyPayload(claim) {
  const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(claim.payload));
  const hash = Array.from(new Uint8Array(digest), byte => byte.toString(16).padStart(2, '0')).join('');
  if (hash !== claim.payloadHash) throw new FillGuardError('integrity', 'The approved payload could not be verified.');
  const payload = JSON.parse(claim.payload);
  if (payload.adapter !== adapter || payload.rows.length !== 6)
    throw new FillGuardError('integrity', 'The approved CBC payload does not match this form version.');
  return payload;
}

export function mountDraftFill(form, button, status) {
  const pageUrl = location.href;
  let pendingReceipt;

  function readForm() {
    if (location.href !== pageUrl || location.pathname !== '/hmis-demo.html' ||
      !form.isConnected || form.hidden || form.dataset.adapter !== adapter || document.querySelector('dialog[open]'))
      throw new FillGuardError('context', 'The lab form changed or a dialog is open. Check the active order.');
    const { facilityId, orderId, patientId, panelId } = form.dataset;
    const fields = Array.from(form.querySelectorAll('input[data-test-code]'), input => ({
      input, code: input.dataset.testCode, unit: input.dataset.unit, value: input.value,
      editable: !input.matches(':disabled') && !input.readOnly && input.getClientRects().length > 0,
    }));
    return { order: { facilityId, orderId, patientId, panelId }, fields };
  }

  function checkOrder(order, expiresAt) {
    const current = readForm();
    if (Date.now() >= Date.parse(expiresAt)) throw new FillGuardError('interrupted', 'The fill claim expired.');
    if (!sameOrder(order, current.order)) throw new FillGuardError('context', 'The active lab order changed.');
    return current.fields;
  }

  function readValue(order, expiresAt, row) {
    const fields = checkOrder(order, expiresAt).filter(field => field.code === row.code);
    if (fields.length !== 1 || fields[0].unit !== row.unit || !fields[0].editable)
      throw new FillGuardError('mapping', 'Check the mapping and unit for ' + row.code + '.');
    return fields[0];
  }

  function assertValue(order, expiresAt, row) {
    const { value } = readValue(order, expiresAt, row);
    if (value !== row.value)
      throw new FillGuardError('readback', row.code + ' expected “' + row.value +
        '”, and the draft shows “' + value + '”.', row.code, 'mismatched');
  }

  async function recordReceipt() {
    const { url, receipt, summary } = pendingReceipt;
    try {
      await send(url, 'PUT', receipt);
      status.textContent = summary;
      pendingReceipt = undefined;
      button.textContent = 'Fill approved draft';
    } catch {
      status.textContent = summary + ' The receipt could not be recorded.';
      button.textContent = 'Retry receipt';
    }
  }

  button.addEventListener('click', async () => {
    button.disabled = true;
    let claim, url, summary;
    let outcome = 'blocked';
    let reason = null;
    let edited = false;
    const outcomes = new Map();
    try {
      if (pendingReceipt) {
        await recordReceipt();
        return;
      }
      status.textContent = 'Checking the approved draft…';
      const { order } = readForm();
      url = '/api/hmis/demo/orders/' + encodeURIComponent(order.orderId);
      claim = await send(url + '/claim', 'POST', { patientId: order.patientId, panelId: order.panelId });
      const payload = await verifyPayload(claim);
      const current = readForm();
      const edits = planResultFill(order, current.order, payload, current.fields);
      const toFill = new Set(edits.map(edit => edit.code));

      for (const row of payload.rows) {
        if (toFill.has(row.code)) {
          const field = readValue(order, claim.expiresAt, row);
          field.input.focus();
          const latest = readValue(order, claim.expiresAt, row);
          if (latest.input !== field.input || document.activeElement !== field.input || latest.value !== '')
            throw new FillGuardError('context', 'The destination field changed during filling.');
          edited = true;
          field.input.value = row.value;
          field.input.dispatchEvent(new InputEvent('input', { bubbles: true, data: row.value, inputType: 'insertText' }));
          if (readValue(order, claim.expiresAt, row).input !== field.input)
            throw new FillGuardError('context', 'The destination field changed during filling.');
          field.input.dispatchEvent(new Event('change', { bubbles: true }));
          if (readValue(order, claim.expiresAt, row).input !== field.input)
            throw new FillGuardError('context', 'The destination field changed during filling.');
          field.input.blur();
          // The synthetic form's input and change handlers settle by the next task.
          await new Promise(resolve => setTimeout(resolve, 0));
        }
        assertValue(order, claim.expiresAt, row);
        outcomes.set(row.code, toFill.has(row.code) ? 'matched' : 'already_synced');
      }
      for (const row of payload.rows) assertValue(order, claim.expiresAt, row);
      outcome = 'draft_verified';
      summary = verified;
    } catch (error) {
      outcome = edited ? 'partial_fill' : 'blocked';
      reason = error instanceof FillGuardError ? error.reason : 'interrupted';
      if (error instanceof FillGuardError && error.code) outcomes.set(error.code, error.outcome);
      summary = (edited ? 'Partial fill — review required. ' : 'Fill blocked. ') + error.message;
    } finally {
      if (claim) {
        pendingReceipt = {
          url: url + '/attempts/' + claim.attemptId,
          summary,
          receipt: { status: outcome, reason, fields: Array.from(outcomes, ([code, fieldOutcome]) => ({ code, outcome: fieldOutcome })) },
        };
        await recordReceipt();
      } else if (summary) {
        status.textContent = summary;
      }
      button.disabled = false;
    }
  });
}
