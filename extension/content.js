(async () => {
  const form = document.querySelector('form[data-order-id][data-adapter="synthetic-cbc-v1"]');
  const fallback = form?.querySelector('#fetch-demo-result');
  const status = form?.querySelector('#fetch-status');
  if (!fallback || !status || fallback.disabled) return;

  const { mountDraftFill } = await import(chrome.runtime.getURL('fill-draft.mjs'));
  if (fallback.disabled) return;
  const button = fallback.cloneNode(true);
  button.removeAttribute('id');
  button.dataset.reportRelayExtension = 'true';
  mountDraftFill(form, button, status);
  fallback.replaceWith(button);
})();
