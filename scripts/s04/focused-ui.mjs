// Focused browser checks for localized dates, pagination and future events.
import fs from 'node:fs/promises';
import path from 'node:path';

const out = process.env.S04_AUDIT_OUTPUT, password = process.env.S04_OWNER_PASSWORD;
if (!out || !password) throw Error('Missing protected audit configuration');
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
  const message = JSON.parse(data);
  if (!message.id) return;
  const item = pending.get(message.id); pending.delete(message.id);
  if (item) message.error ? item.reject(Error(message.error.message)) : item.resolve(message.result);
};
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
async function evaluate(expression) {
  const result = await send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
  if (result.exceptionDetails) throw Error('Browser evaluation failed');
  return result.result.value;
}
async function waitFor(expression) {
  for (let i = 0; i < 100; i++) {
    try { if (await evaluate(expression)) return; } catch {}
    await sleep(150);
  }
  throw Error('Browser wait timed out');
}
async function go(route) {
  await send('Page.navigate', { url: 'http://127.0.0.1:5148' + route });
  await sleep(400); await waitFor('document.readyState === "complete"');
}
async function screenshot(name) {
  await evaluate(`(() => {
    const walker=document.createTreeWalker(document.body,NodeFilter.SHOW_TEXT); let node;
    while(node=walker.nextNode()) if(!['SCRIPT','STYLE'].includes(node.parentElement?.tagName))
      node.textContent=node.textContent.replace(/[A-Z0-9._%+-]+@[A-Z0-9.-]+\\.[A-Z]{2,}/gi,'[đã ẩn]')
        .replace(/\\b0[35789]\\d{8}\\b/g,'[đã ẩn]');
  })()`);
  const image = await send('Page.captureScreenshot', { format: 'png' });
  await fs.writeFile(path.join(out, 'screenshots', name + '.png'), Buffer.from(image.data, 'base64'));
}
function check(name, ok) { checks.push({ check: name, result: ok ? 'PASS' : 'FAIL' }); }
try {
  context = (await send('Target.createBrowserContext', {}, undefined)).browserContextId;
  const target = await send('Target.createTarget', { url: 'about:blank', browserContextId: context }, undefined);
  session = (await send('Target.attachToTarget', { targetId: target.targetId, flatten: true }, undefined)).sessionId;
  for (const method of ['Page.enable', 'Runtime.enable']) await send(method);
  await send('Emulation.setDeviceMetricsOverride', { width: 1440, height: 900, deviceScaleFactor: 1, mobile: false });
  await go('/admin/login');
  await evaluate(`(() => { const f=document.querySelector('form'); f.elements.Email.value='s04.owner@example.com';
    f.elements.Password.value=${JSON.stringify(password)}; f.requestSubmit(); })()`).catch(() => {});
  await waitFor("location.pathname === '/admin/dashboard'");
  check('public-field-date-formats-equivalent', await evaluate(`(async () => {
    const read=async date=>{
      const response=await fetch('/fields?date='+encodeURIComponent(date)+'&time=07:00&durationMinutes=60');
      const doc=new DOMParser().parseFromString(await response.text(),'text/html');
      return {ok:response.ok,date:doc.querySelector('#date')?.value,
        fields:[...doc.querySelectorAll('a[href^="/fields/"]')].map(a=>a.getAttribute('href')).sort().join('|')};
    };
    const local=await read('31/12/2026'), iso=await read('2026-12-31');
    return local.ok && iso.ok && local.date==='31/12/2026' && iso.date===local.date
      && local.fields.length>0 && local.fields===iso.fields;
  })()`));
  await go('/admin/reports?from=2026-11-01&to=2026-11-30');
  await waitFor("!!document.querySelector('#from-display')");
  check('report-local-date-labels', await evaluate(`document.querySelector('#from-display').value==='01/11/2026'
    && document.querySelector('#to-display').value==='30/11/2026'
    && !!document.querySelector('label[for="from-display"]')`));
  await screenshot('reports-nov-local-date');
  check('invalid-local-date-rejected', await evaluate(`(() => {
    const d=document.querySelector('#from-display'); d.value='31/11/2026'; d.dispatchEvent(new Event('input'));
    return !d.checkValidity() && document.querySelector('#from').value==='';
  })()`));
  await evaluate(`(() => { const d=document.querySelector('#from-display'); d.value='02/11/2026';
    d.dispatchEvent(new Event('input')); d.form.requestSubmit(); })()`).catch(() => {});
  await waitFor("location.search.includes('from=2026-11-02')");
  check('valid-local-date-submitted-as-iso', true);
  await go('/admin/fields');
  const edit = await evaluate("document.querySelector('a[href$=\"/edit\"]')?.getAttribute('href')");
  if (!edit) throw Error('No field edit link');
  await go(edit); await waitFor("!!document.querySelector('[id$=\"EffectiveFrom-display\"]')");
  check('field-date-and-time-labels', await evaluate(`(() => {
    const date=document.querySelector('[id$="EffectiveFrom-display"]');
    const time=document.querySelector('input[name$="StartTimeText"]');
    return /^\\d{2}\\/\\d{2}\\/\\d{4}$/.test(date.value) && !!date.labels.length
      && /^\\d{2}:\\d{2}$/.test(time.value) && !!time.labels.length;
  })()`));
  check('validation-scripts-once-in-order', await evaluate(`(() => {
    const scripts=[...document.scripts].map(s=>s.getAttribute('src')||'');
    const jquery=scripts.findIndex(s=>s.includes('/jquery/dist/jquery.min.js'));
    const validate=scripts.findIndex(s=>s.includes('/jquery-validation/dist/jquery.validate.min.js'));
    const unobtrusive=scripts.findIndex(s=>s.includes('/jquery-validation-unobtrusive/'));
    return jquery>=0 && validate>jquery && unobtrusive>validate
      && scripts.filter(s=>s.includes('/jquery-validation/dist/jquery.validate.min.js')).length===1
      && !!window.jQuery?.validator;
  })()`));
  check('client-validation-feedback', await evaluate(`(() => {
    const input=document.querySelector('input[name="Name"]'); if(!input?.form || !window.jQuery) return false;
    const value=input.value; input.value='';
    const valid=window.jQuery(input).valid(); const feedback=!!input.getAttribute('aria-describedby');
    input.value=value; return !valid && feedback;
  })()`));
  await evaluate("document.querySelector('[id$=\"EffectiveFrom-display\"]').scrollIntoView({block:'center'})");
  await sleep(250); await screenshot('field-pricing-local-date');
  await evaluate("document.querySelector('input[name$=\"StartTimeText\"]').scrollIntoView({block:'center'})");
  await sleep(250); await screenshot('field-time-input');
  await go('/admin/bookings?page=2');
  await waitFor("!!document.querySelector('nav[aria-label=\"Phân trang lịch đặt sân\"]')");
  check('booking-pagination-page-two', await evaluate(`document.querySelector('nav[aria-label="Phân trang lịch đặt sân"]').textContent.includes('Trang 2')
    && !!document.querySelector('nav[aria-label="Phân trang lịch đặt sân"] a')`));
  await evaluate("document.querySelector('nav[aria-label=\"Phân trang lịch đặt sân\"]').scrollIntoView({block:'center'})");
  await sleep(250); await screenshot('admin-bookings-page-2');
  await go('/admin/schedule?date=2026-12-29');
  await waitFor("!!document.querySelector('.fc-timegrid-event')");
  const pendingEvent = await evaluate(`(() => {
    const e=[...document.querySelectorAll('.fc-timegrid-event')].find(x=>x.textContent.includes('Chờ thanh toán'));
    if(e) e.scrollIntoView({block:'center'}); return !!e;
  })()`);
  check('future-pending-visible', pendingEvent);
  if (pendingEvent) { await sleep(250); await screenshot('future-pending-calendar'); }
  const pendingList = await evaluate(`(() => {
    const e=[...document.querySelectorAll('section')].find(x=>x.textContent.includes('Chờ cọc · S04-20261229'));
    if(e) e.scrollIntoView({block:'center'}); return !!e;
  })()`);
  check('future-pending-actions-visible', pendingList);
  if (pendingList) { await sleep(250); await screenshot('future-pending-actions'); }
} catch (error) {
  checks.push({ check: 'focused-ui', result: 'ERROR', detail: error.message });
} finally {
  if (context) await send('Target.disposeBrowserContext', { browserContextId: context }, undefined).catch(() => {});
  await fs.writeFile(path.join(out, 'logs', 'focused-ui.json'), JSON.stringify(checks, null, 2));
  console.log(JSON.stringify(checks)); ws.close();
}
