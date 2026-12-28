// Read-only browser exercise of the real public quote and 15-second availability refresh.
import fs from 'node:fs/promises';
import path from 'node:path';

const out = process.env.S04_AUDIT_OUTPUT;
if (!out) throw Error('Missing evidence directory');
const bookingFlow = process.env.S04_GUEST_BOOKING === '1';
const port = bookingFlow ? 5149 : 5148;
const endpoint = await (await fetch('http://127.0.0.1:9228/json/version')).json();
const ws = new WebSocket(endpoint.webSocketDebuggerUrl);
await new Promise((resolve, reject) => { ws.onopen = resolve; ws.onerror = reject; });
let next = 0, session, context;
const pending = new Map(), checks = [];
function send(method, params = {}, id = session) {
  return new Promise((resolve, reject) => {
    const key = ++next; pending.set(key, { resolve, reject });
    ws.send(JSON.stringify({ id: key, method, params, ...(id ? { sessionId: id } : {}) }));
  });
}
ws.onmessage = ({ data }) => {
  const m = JSON.parse(data), p = pending.get(m.id);
  if (p) { pending.delete(m.id); m.error ? p.reject(Error(m.error.message)) : p.resolve(m.result); }
};
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
async function evaluate(expression) {
  const r = await send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
  if (r.exceptionDetails) throw Error('Browser evaluation failed');
  return r.result.value;
}
async function waitFor(expression, timeout = 15000) {
  for (let elapsed = 0; elapsed < timeout; elapsed += 150) {
    try { if (await evaluate(expression)) return; } catch {}
    await sleep(150);
  }
  throw Error('Browser condition timed out');
}
function check(name, ok) { checks.push({ check: name, result: ok ? 'PASS' : 'FAIL' }); }
try {
  context = (await send('Target.createBrowserContext', {}, undefined)).browserContextId;
  const target = await send('Target.createTarget', { url: 'about:blank', browserContextId: context }, undefined);
  session = (await send('Target.attachToTarget', { targetId: target.targetId, flatten: true }, undefined)).sessionId;
  await send('Page.enable'); await send('Runtime.enable');
  await send('Page.navigate', { url: `http://127.0.0.1:${port}/booking` });
  await waitFor("document.readyState === 'complete' && !!document.querySelector('#gd1-booking-form')");
  await evaluate(`(() => {
    const original=window.fetch.bind(window); window.s04Requests={availability:0,quote:0};
    window.fetch=(url,opts)=>{ const p=String(url); if(p.includes('/availability?')) window.s04Requests.availability++;
      if(p.includes('/booking/quote')) window.s04Requests.quote++; return original(url,opts); };
    const field=document.querySelector('#FieldId'), date=document.querySelector('#BookingDateText');
    if (!field.value) { field.selectedIndex=1; field.dispatchEvent(new Event('change',{bubbles:true})); }
    date.value='05/01/2027'; date.dispatchEvent(new Event('input',{bubbles:true}));
  })()`);
  await waitFor("!!document.querySelector('#gd1-slots input:not(:disabled)')");
  await evaluate(`(() => {
    const phone=document.querySelector('#CustomerPhone'); phone.value='0990000142'; phone.dispatchEvent(new Event('input',{bubbles:true}));
    const radio=document.querySelector('#gd1-slots input:not(:disabled)'); radio.checked=true;
    radio.dispatchEvent(new Event('change',{bubbles:true}));
  })()`);
  await waitFor("!document.querySelector('#gd1-submit').disabled");
  const before = await evaluate(`({field:document.querySelector('#FieldId').value,
    slot:document.querySelector('#gd1-slots input:checked')?.value,phone:document.querySelector('#CustomerPhone').value,
    total:document.querySelector('#gd1-price-total').textContent,requests:{...window.s04Requests}})`);
  await sleep(16500);
  await waitFor(`window.s04Requests.availability > ${before.requests.availability}`);
  const after = await evaluate(`({field:document.querySelector('#FieldId').value,
    slot:document.querySelector('#gd1-slots input:checked')?.value,phone:document.querySelector('#CustomerPhone').value,
    total:document.querySelector('#gd1-price-total').textContent,enabled:!document.querySelector('#gd1-submit').disabled,
    requests:{...window.s04Requests}})`);
  check('real-quote-before-poll', !!before.slot && before.requests.quote > 0);
  check('fifteen-second-refresh-preserves-selection-and-input', before.field === after.field && before.slot === after.slot && before.phone === after.phone);
  check('fifteen-second-refresh-preserves-quote', before.total === after.total && after.enabled);
  if (bookingFlow) {
    await evaluate(`(() => {
      document.querySelector('#CustomerName').value='Khách kiểm thử S04';
      document.querySelector('#payment-method-Cash').checked=true;
      document.querySelector('#gd1-booking-form').requestSubmit();
    })()`);
    await waitFor("location.pathname.startsWith('/booking/success/')");
    const code = await evaluate("location.pathname.split('/').at(-1)");
    check('guest-booking-created-without-external-payment', !!code && await evaluate("document.body.innerText.includes('Hướng dẫn thanh toán')"));
    await send('Page.navigate', { url: `http://127.0.0.1:${port}/booking/lookup` });
    await waitFor("!!document.querySelector('[name=BookingCode]')");
    await evaluate(`(() => { const f=document.querySelector('[name=BookingCode]').form;
      f.elements.BookingCode.value=${JSON.stringify(code)}; f.elements.CustomerPhone.value='0990000142'; f.requestSubmit(); })()`);
    await waitFor(`document.body.innerText.includes(${JSON.stringify(code)})`);
    check('guest-lookup-matches-created-booking', true);
  }
} catch (error) {
  checks.push({ check: 'polling-audit', result: 'ERROR', detail: error.message });
} finally {
  if (context) await send('Target.disposeBrowserContext', { browserContextId: context }, undefined).catch(() => {});
  await fs.writeFile(path.join(out, 'logs', bookingFlow ? 'guest-booking.json' : 'polling.json'), JSON.stringify(checks, null, 2));
  console.log(JSON.stringify(checks)); ws.close();
}
