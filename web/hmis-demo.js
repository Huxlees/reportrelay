import { mountDraftFill } from '../extension/fill-draft.mjs';

(() => {
  const orderHash = location.hash;
  const params = new URLSearchParams(orderHash.slice(1));
  const orderId = params.get('order');
  const patientId = params.get('patient');
  const order = document.querySelector('#order');
  if ((location.hostname !== '127.0.0.1' && location.protocol !== 'https:') ||
    !/^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/.test(orderId ?? '') ||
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
  mountDraftFill(form, fetchButton, fetchStatus);
  window.addEventListener('hashchange', () => location.reload());
})();
