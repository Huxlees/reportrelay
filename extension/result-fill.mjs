/**
 * Prepare edits from a snapshot of the active form. The vendor adapter must
 * refresh the snapshot after fetching and validate it before applying edits.
 */
const orderKeys = ['facilityId', 'orderId', 'patientId', 'panelId'];

export function sameOrder(expected, current) {
  return orderKeys.every(key => expected[key] && expected[key] === current[key]);
}

export class FillGuardError extends Error {
  constructor(reason, message, code, outcome) {
    super(message);
    this.reason = reason;
    this.code = code;
    this.outcome = outcome;
  }
}

export function planResultFill(requestedOrder, currentOrder, result, fields) {
  if (!sameOrder(requestedOrder, currentOrder) || !sameOrder(requestedOrder, result)) {
    throw new FillGuardError('context', 'The result does not match the active lab order.');
  }
  if (result.status !== 'approved' || result.rows.length === 0) {
    throw new FillGuardError('integrity', 'There is no approved result to fill.');
  }

  const seen = new Set();
  const edits = [];
  for (const row of result.rows) {
    const matches = fields.filter(field => field.code === row.code);
    if (!row.code || seen.has(row.code) || matches.length !== 1) {
      throw new FillGuardError('mapping', 'The result has a missing or ambiguous test mapping.');
    }
    seen.add(row.code);
    const [field] = matches;
    if (!field.editable || field.unit !== row.unit || typeof row.value !== 'string' || !row.value.trim()) {
      throw new FillGuardError('mapping', row.code + ' or its destination unit needs review.');
    }
    if (field.value !== '' && field.value !== row.value) {
      throw new FillGuardError('conflict', 'An existing result conflicts with the approved value for ' + row.code + '.', row.code, 'conflict');
    }
    if (field.value === '') edits.push({ code: row.code, value: row.value });
  }
  return edits;
}
