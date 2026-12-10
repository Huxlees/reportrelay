import { planResultFill } from './result-fill.mjs';

chrome.runtime.onMessage.addListener((message, sender, respond) => {
  if (!sender.url || message.type !== 'plan-fill') return;
  const url = new URL(sender.url);
  if (url.hostname !== '127.0.0.1' || url.pathname !== '/hmis-demo.html') return;
  try {
    respond({ edits: planResultFill(message.requestedOrder, message.currentOrder, message.result, message.fields) });
  } catch (error) {
    respond({ error: error.message });
  }
});
