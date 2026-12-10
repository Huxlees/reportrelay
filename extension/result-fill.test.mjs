import assert from 'node:assert/strict';
import test from 'node:test';
import { planResultFill } from './result-fill.mjs';

const order = { facilityId: 'demo', orderId: 'CBC-1', patientId: 'RR-1001', panelId: 'CBC' };
const fields = [
  { code: 'HGB', unit: 'g/dL', value: '', editable: true },
  { code: 'MCV', unit: 'fL', value: '90', editable: true },
];
const result = {
  ...order,
  status: 'approved',
  rows: [{ code: 'HGB', unit: 'g/dL', value: '13.2' }, { code: 'MCV', unit: 'fL', value: '90' }],
};

test('plans edits only for blank mapped fields and treats matching values as already filled', () => {
  assert.deepEqual(planResultFill(order, order, result, fields), [{ code: 'HGB', value: '13.2' }]);
  const filled = [{ ...fields[0], value: '13.2' }, fields[1]];
  assert.deepEqual(planResultFill(order, order, result, filled), []);
  assert.equal(fields[0].value, '');
});

test('blocks mismatched orders and results', () => {
  for (const key of Object.keys(order)) {
    assert.throws(() => planResultFill(order, { ...order, [key]: 'other' }, result, fields), /active lab order/);
    assert.throws(() => planResultFill(order, order, { ...result, [key]: 'other' }, fields), /active lab order/);
  }
  for (const status of ['needs_review', 'rejected']) {
    assert.throws(() => planResultFill(order, order, { ...result, status }, fields), /approved result/);
  }
});

test('blocks conflicts and form drift without changing any field', () => {
  const invalidMappings = [
    [fields[0]],
    [...fields, fields[1]],
    [fields[0], { ...fields[1], unit: 'L' }],
    [fields[0], { ...fields[1], editable: false }],
    [fields[0], { ...fields[1], value: '91' }],
  ];
  for (const mapping of invalidMappings) {
    assert.throws(() => planResultFill(order, order, result, mapping));
    assert.equal(mapping[0].value, '');
  }
  assert.throws(() => planResultFill(order, order, { ...result, rows: [result.rows[0], result.rows[0]] }, fields), /ambiguous/);
});
