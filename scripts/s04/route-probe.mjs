// Additional read-only browser coverage for routes in the S01 inventory.
import fs from 'node:fs/promises';
import path from 'node:path';

const out = process.env.S04_AUDIT_OUTPUT;
const lateOnly = process.env.S04_LATE_ONLY === '1';
if (!out || !process.env.S04_OWNER_PASSWORD || (!lateOnly && !process.env.S04_PASSWORD_customer05)) throw Error('Missing audit configuration');
const endpoint = await (await fetch('http://127.0.0.1:9228/json/version')).json();
const ws = new WebSocket(endpoint.webSocketDebuggerUrl);
await new Promise((resolve, reject) => { ws.onopen = resolve; ws.onerror = reject; });
let next = 0;
const pending = new Map(), contexts = [], statuses = new Map(), rows = [];
function send(method, params = {}, id) {
  return new Promise((resolve, reject) => {
    const key = ++next; pending.set(key, { resolve, reject });
    ws.send(JSON.stringify({ id: key, method, params, ...(id ? { sessionId: id } : {}) }));
  });
}
ws.onmessage = ({ data }) => {
  const m = JSON.parse(data);
  if (m.method === 'Network.responseReceived' && m.params.type === 'Document') statuses.set(m.sessionId, m.params.response.status);
  if (!m.id) return;
  const p = pending.get(m.id); pending.delete(m.id);
  if (p) m.error ? p.reject(Error(m.error.message)) : p.resolve(m.result);
};
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
async function evaluate(id, expression) {
  const r = await send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true }, id);
  if (r.exceptionDetails) throw Error('Browser evaluation failed');
  return r.result.value;
}
async function ready(id) {
  for (let i = 0; i < 100; i++) {
    await sleep(100);
    try { if (await evaluate(id, 'document.readyState==="complete"')) { await sleep(150); return; } } catch {}
  }
  throw Error('Navigation timed out');
}
async function page() {
  const c = (await send('Target.createBrowserContext')).browserContextId; contexts.push(c);
  const t = await send('Target.createTarget', { url: 'about:blank', browserContextId: c });
  const id = (await send('Target.attachToTarget', { targetId: t.targetId, flatten: true })).sessionId;
  for (const method of ['Page.enable','Runtime.enable','Network.enable']) await send(method, {}, id);
  await send('Network.setBlockedURLs', { urls: ['https://*'] }, id);
  await send('Emulation.setDeviceMetricsOverride', { width: 1440, height: 900, deviceScaleFactor: 1, mobile: false }, id);
  return id;
}
async function go(id, role, route, expectedPath = route.split('?')[0]) {
  if (!route.startsWith('/')) throw Error('Local routes only');
  statuses.delete(id);
  await send('Page.navigate', { url: 'http://127.0.0.1:5148' + route }, id);
  await sleep(200); await ready(id);
  const info = await evaluate(id, '({path:location.pathname,h1:document.querySelectorAll("h1").length})');
  const status = statuses.get(id) || 0;
  rows.push({ role, route: route.split('?')[0], kind: 'page', status, finalPath: info.path,
    h1: info.h1, result: status === 200 && info.path === expectedPath ? 'PASS' : 'REVIEW' });
}
async function login(id, role, url, email, password, identifier) {
  await go(id, role, url);
  await evaluate(id, `(() => {const f=document.querySelector('form');f.elements[${JSON.stringify(identifier)}].value=${JSON.stringify(email)};
    f.elements.Password.value=${JSON.stringify(password)};f.requestSubmit();})()`).catch(() => {});
  await sleep(500); await ready(id);
  if ((await evaluate(id, 'location.pathname')).includes('login')) throw Error('Login failed');
}
async function request(id, role, route, type) {
  const r = await evaluate(id, `(async()=>{const r=await fetch(${JSON.stringify(route)});
    return {status:r.status,type:r.headers.get('content-type')||''};})()`);
  rows.push({ role, route: route.split('?')[0], kind: 'request', status: r.status, finalPath: '',
    h1: '', result: r.status === 200 && r.type.includes(type) ? 'PASS' : 'REVIEW' });
}
try {
  if (lateOnly) {
    const guest = await page();
    await go(guest, 'guest', '/fields');
    const field = await evaluate(guest, 'new URL(document.querySelector(\'a[href^="/booking?fieldId="]\').href).searchParams.get("fieldId")');
    const owner = await page();
    await login(owner, 'owner', '/admin/login', 's04.owner@example.com', process.env.S04_OWNER_PASSWORD, 'Email');
    await go(owner, 'owner', '/admin/bookings/create?fieldId=' + field + '&date=2026-12-30&startMinute=1410');
    const values = await evaluate(owner, '({duration:document.querySelector("#DurationMinutes")?.value,hasThirty:!!document.querySelector("#DurationMinutes option[value=\\"30\\"]")})');
    rows.push({ kind: 'late-prefill', result: values.duration === '30' && values.hasThirty ? 'PASS' : 'REVIEW', ...values });
  } else {
  const guest = await page();
  for (const route of ['/admin/login','/Home/Error','/dev/design-system']) await go(guest, 'guest', route);
  await go(guest, 'guest', '/fields');
  const field = await evaluate(guest, "new URL(document.querySelector('a[href^=\"/booking?fieldId=\"]').href).searchParams.get('fieldId')");
  await request(guest, 'guest', '/fields/' + field + '/availability?date=31%2F12%2F2026&durationMinutes=60', 'application/json');

  const customer = await page();
  await login(customer, 'customer05', '/account/login', 's04.customer05@example.com', process.env.S04_PASSWORD_customer05, 'Identifier');
  await go(customer, 'customer05', '/account/bookings');
  const links = await evaluate(customer, `(() => {
    const all=[...document.querySelectorAll('a[href]')].map(a=>a.getAttribute('href'));
    return {rebook:all.find(x=>/^\\/account\\/bookings\\/[0-9a-f-]+\\/rebook$/.test(x)),
      reschedule:all.find(x=>/^\\/booking\\/manage\\/customer\\/[0-9a-f-]+\\/reschedule$/.test(x)),
      detail:all.find(x=>x.startsWith('/booking/success/')),
      pay:all.find(x=>x.startsWith('/booking/pay/'))};
  })()`);
  if (links.detail) await go(customer, 'customer05', links.detail);
  if (links.reschedule) await go(customer, 'customer05', links.reschedule);
  if (links.rebook) await go(customer, 'customer05', links.rebook, '/booking');
  if (links.pay) {
    await go(customer, 'customer05', links.pay);
    await request(customer, 'customer05', links.pay + '/status', 'application/json');
  }

  const owner = await page();
  await login(owner, 'owner', '/admin/login', 's04.owner@example.com', process.env.S04_OWNER_PASSWORD, 'Email');
  await go(owner, 'owner', '/admin/bookings');
  const detail = await evaluate(owner, "document.querySelector('a[href^=\"/admin/bookings/\"]:not([href*=\"create\"])')?.getAttribute('href')");
  if (detail) await go(owner, 'owner', detail + '/settlement');
  for (const route of ['/admin/api/dashboard/revenue?from=2026-11-01&to=2026-11-30',
    '/admin/api/dashboard/revenue-waterfall?from=2026-11-01&to=2026-11-30',
    '/admin/api/dashboard/bookings?from=2026-11-01&to=2026-11-30',
    '/admin/api/dashboard/utilization?from=2026-11-01&to=2026-11-30',
    '/admin/api/schedule/events?start=2026-11-17&end=2026-11-18']) await request(owner, 'owner', route, 'application/json');
  for (const route of ['/admin/reports/revenue.csv?from=2026-11-01&to=2026-11-30',
    '/admin/staff/payroll.csv?month=2026-11']) await request(owner, 'owner', route, 'text/csv');
  }
} catch (error) {
  rows.push({ role: '', route: '', kind: 'error', status: 0, finalPath: '', h1: '', result: 'REVIEW', detail: error.message });
} finally {
  for (const browserContextId of contexts) await send('Target.disposeBrowserContext', { browserContextId }).catch(() => {});
  await fs.writeFile(path.join(out, 'logs', lateOnly ? 'late-prefill.json' : 'route-probe.json'), JSON.stringify(rows, null, 2));
  console.log('Additional read-only checks:', rows.length, 'review:', rows.filter(r=>r.result!=='PASS').length);
  ws.close();
}
