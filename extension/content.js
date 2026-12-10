(() => {
  if (location.hostname !== '127.0.0.1' || location.pathname !== '/hmis-demo.html') return;
  const form = document.querySelector('form[data-order-id]');
  if (!form) return;

  const button = document.createElement('button');
  button.type = 'button';
  button.textContent = 'Fetch result';
  button.dataset.reportRelayExtension = 'true';
  const localFetch = form.querySelector('#fetch-demo-result');
  if (localFetch) localFetch.hidden = true;
  const status = document.createElement('output');
  status.setAttribute('role', 'status');
  form.append(button, status);

  function readForm() {
    const { facilityId, orderId, patientId, panelId } = form.dataset;
    const inputs = Array.from(form.querySelectorAll('input[data-test-code]'));
    return {
      order: { facilityId, orderId, patientId, panelId },
      fields: inputs.map(input => ({
        code: input.dataset.testCode,
        unit: input.dataset.unit,
        value: input.value,
        editable: !input.matches(':disabled') && !input.readOnly,
      })),
      inputs,
    };
  }

  button.addEventListener('click', async () => {
    button.disabled = true;
    status.textContent = 'Fetching approved result…';
    try {
      const requestedOrder = readForm().order;
      const response = await fetch('/api/hmis/demo/orders/' + encodeURIComponent(requestedOrder.orderId) + '/result',
        { cache: 'no-store', signal: AbortSignal.timeout(8000) });
      if (response.status === 401) throw new Error('Reopen the workspace in ReportRelay and try again.');
      if (!response.ok) throw new Error('There is no approved result for this demo order.');
      const result = await response.json();

      const { order: currentOrder, fields, inputs } = readForm();
      const plan = await chrome.runtime.sendMessage({
        type: 'plan-fill', requestedOrder, currentOrder, fields, result,
      });
      if (plan.error) throw new Error(plan.error);

      const latest = readForm();
      if (!form.isConnected || JSON.stringify(latest.order) !== JSON.stringify(currentOrder) ||
        JSON.stringify(latest.fields) !== JSON.stringify(fields) ||
        latest.inputs.some((input, index) => input !== inputs[index])) {
        throw new Error('The lab form changed. Fetch the result again.');
      }
      for (const edit of plan.edits) {
        const input = inputs[fields.findIndex(field => field.code === edit.code)];
        input.value = edit.value;
      }
      status.textContent = plan.edits.length
        ? 'Values filled. Review and save in HMIS.'
        : 'The mapped values already match.';
    } catch (error) {
      status.textContent = error.message;
    } finally {
      button.disabled = false;
    }
  });
})();
