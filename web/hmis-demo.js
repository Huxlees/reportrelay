import { planResultFill } from '../extension/result-fill.mjs';

(() => {
  const orderHash = location.hash;
  const params = new URLSearchParams(orderHash.slice(1));
  const orderId = params.get('order');
  const patientId = params.get('patient');
  const order = document.querySelector('#order');
  if (location.hostname !== '127.0.0.1' || !/^[a-f0-9-]{36}$/.test(orderId ?? '') ||
    !/^RR-[0-9]{4}$/.test(patientId ?? '')) {
    order.textContent = 'Open a synthetic CBC order from ReportRelay.';
    return;
  }
  const form = document.querySelector('form');
  const status = document.querySelector('#saved');
  form.dataset.orderId = orderId;
  form.dataset.patientId = patientId;
  form.hidden = false;
  order.textContent = 'Order ' + orderId + ' for ' + patientId;

  const key = 'reportrelay:synthetic-hmis:' + orderId + ':' + patientId;
  const saved = JSON.parse(sessionStorage.getItem(key) || 'null');
  if (saved) {
    for (const input of form.querySelectorAll('input')) input.value = saved[input.name] ?? '';
    status.textContent = 'Previously saved test order loaded.';
  }
  form.addEventListener('submit', event => {
    event.preventDefault();
    sessionStorage.setItem(key, JSON.stringify(Object.fromEntries(new FormData(form))));
    status.textContent = 'Test order saved.';
  });
  const fetchButton = document.querySelector('#fetch-demo-result');
  const fetchStatus = document.querySelector('#fetch-status');
  const readOrder = () => {
    const { facilityId, orderId, patientId, panelId } = form.dataset;
    return { facilityId, orderId, patientId, panelId };
  };
  fetchButton.addEventListener('click', async () => {
    fetchButton.disabled = true;
    fetchStatus.textContent = 'Fetching approved result…';
    try {
      const requestedOrder = readOrder();
      const response = await fetch('/api/hmis/demo/orders/' + encodeURIComponent(requestedOrder.orderId) + '/result',
        { cache: 'no-store', signal: AbortSignal.timeout(8000) });
      if (response.status === 401) throw new Error('Reopen the workspace in ReportRelay and try again.');
      if (!response.ok) throw new Error('There is no approved result for this demo order.');

      const result = await response.json();
      const inputs = Array.from(form.querySelectorAll('input[data-test-code]'));
      const fields = inputs.map(input => ({
        code: input.dataset.testCode,
        unit: input.dataset.unit,
        value: input.value,
        editable: !input.matches(':disabled') && !input.readOnly,
      }));
      if (!form.isConnected || location.hash !== orderHash) {
        throw new Error('The lab form changed. Open the order again.');
      }
      const edits = planResultFill(requestedOrder, readOrder(), result, fields);
      for (const edit of edits) inputs[fields.findIndex(field => field.code === edit.code)].value = edit.value;
      fetchStatus.textContent = edits.length ? 'Values filled. Review and save.' : 'The mapped values already match.';
    } catch (error) {
      fetchStatus.textContent = error.message;
    } finally {
      fetchButton.disabled = false;
    }
  });
  window.addEventListener('hashchange', () => location.reload());
})();
