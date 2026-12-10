/**
 * Prepare edits from a snapshot of the active form. The vendor adapter must
 * refresh the snapshot after fetching and validate it before applying edits.
 */
export function planResultFill(requestedOrder, currentOrder, result, fields) {
  const orderKeys = ['facilityId', 'orderId', 'patientId', 'panelId'];
  if (orderKeys.some(key => !requestedOrder[key] ||
    requestedOrder[key] !== currentOrder[key] || requestedOrder[key] !== result[key])) {
    throw new Error('The result does not match the active lab order.');
  }
  if (result.status !== 'approved' || result.rows.length === 0) {
    throw new Error('There is no approved result to fill.');
  }

  const seen = new Set();
  const edits = [];
  for (const row of result.rows) {
    const matches = fields.filter(field => field.code === row.code);
    if (!row.code || seen.has(row.code) || matches.length !== 1) {
      throw new Error('The result has a missing or ambiguous test mapping.');
    }
    seen.add(row.code);
    const [field] = matches;
    if (!field.editable || field.unit !== row.unit || typeof row.value !== 'string' || !row.value.trim()) {
      throw new Error('A test value or its destination needs review.');
    }
    if (field.value !== '' && field.value !== row.value) {
      throw new Error('An existing result conflicts with the approved value.');
    }
    if (field.value === '') edits.push({ code: row.code, value: row.value });
  }
  return edits;
}
