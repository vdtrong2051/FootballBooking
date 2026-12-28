// Run after the S04TimePersistenceTests midnight fixture on the dedicated test DB.
// The local application on 5149 must use that DB and a synthetic test Owner.
import fs from 'node:fs/promises';
import path from 'node:path';

const out = process.env.S04_AUDIT_OUTPUT;
const password = process.env.S04_OWNER_PASSWORD;
if (!out || !password) throw Error('Missing protected audit configuration');
const endpoint = await (await fetch('http://127.0.0.1:9228/json/version')).json();
const ws = new WebSocket(endpoint.webSocketDebuggerUrl);
await new Promise((resolve, reject) => { ws.onopen = resolve; ws.onerror = reject; });
let next = 0, session, context;
const pending = new Map(), checks = [], observations = {};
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
  const r = await send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
  if (r.exceptionDetails) throw Error('Browser evaluation failed');
  return r.result.value;
}
async function waitFor(expression) {
  for (let i = 0; i < 100; i++) {
    try { if (await evaluate(expression)) return; } catch {}
    await sleep(150);
  }
  throw Error('Browser wait timed out');
}
async function go(route) {
  await send('Page.navigate', { url: 'http://127.0.0.1:5149' + route });
  await sleep(400); await waitFor('document.readyState === "complete"');
}
function check(name, ok) { checks.push({ check: name, result: ok ? 'PASS' : 'FAIL' }); }
try {
  context = (await send('Target.createBrowserContext')).browserContextId;
  const target = await send('Target.createTarget', { url: 'about:blank', browserContextId: context });
  session = (await send('Target.attachToTarget', { targetId: target.targetId, flatten: true })).sessionId;
  for (const method of ['Page.enable','Runtime.enable']) await send(method);
  await send('Network.enable');
  await send('Network.setBlockedURLs', { urls: ['https://*'] });
  await send('Emulation.setDeviceMetricsOverride', { width: 1440, height: 900, deviceScaleFactor: 1, mobile: false });
  await go('/admin/login');
  await evaluate(`(() => {const f=document.querySelector('form');f.elements.Email.value='s04.owner@example.com';
    f.elements.Password.value=${JSON.stringify(password)};f.requestSubmit();})()`).catch(() => {});
  await waitFor("location.pathname === '/admin/dashboard'");
  await go('/admin/schedule?date=2026-12-03');
  await waitFor("!!document.querySelector('.fc-timegrid-event[href]')");
  observations.api = await evaluate(`(async () => {
    const response=await fetch('/admin/api/schedule/events?start=2026-12-03&end=2026-12-04');
    return (await response.json()).filter(x=>x.url).map(x=>({start:x.start,end:x.end}));
  })()`);
  check('confirmed-midnight-api', observations.api.some(x => x.start === '2026-12-03T23:30:00' && x.end === '2026-12-04T00:00:00'));
  await evaluate("document.querySelector('.fc-timegrid-event[href]').scrollIntoView({block:'center',inline:'nearest'})");
  await sleep(500);
  observations.geometry = await evaluate(`(() => {
    const e=document.querySelector('.fc-timegrid-event[href]'), c=e.closest('.fc-timegrid-col');
    const r=e.getBoundingClientRect(), col=c.getBoundingClientRect(), text=e.querySelector('.fb-schedule-event-content').getBoundingClientRect();
    const labels=[...e.querySelectorAll('.fb-schedule-event-compact span, .fb-schedule-event-compact strong, .fb-schedule-event-time-only')]
      .filter(n=>n.getBoundingClientRect().width>0&&n.getBoundingClientRect().height>0).map(n=>n.getBoundingClientRect());
    return {time:e.querySelector('.fb-schedule-event-time-only')?.textContent ||
      e.querySelector('.fb-schedule-event-time')?.textContent || e.textContent,
      height:Math.round(r.height), within:r.left>=col.left-2&&r.right<=col.right+2&&text.left>=r.left-2&&text.right<=r.right+2
      &&labels.length>0&&labels.every(n=>n.top>=r.top-1&&n.bottom<=r.bottom+1&&n.left>=r.left-1&&n.right<=r.right+1)};
  })()`);
  check('midnight-event-rendered-within-column', observations.geometry.within && observations.geometry.time.includes('23:30'));
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  await fs.writeFile(path.join(out, 'screenshots', 'calendar-midnight-test-fixture.png'), Buffer.from(shot.data, 'base64'));
  await evaluate("document.querySelector('.fc-timegrid-event[href]').click()").catch(() => {});
  await waitFor("location.pathname.startsWith('/admin/bookings/')");
  check('midnight-event-detail-navigation', true);
} catch (error) {
  checks.push({ check: 'midnight-audit', result: 'ERROR', detail: error.message });
} finally {
  if (context) await send('Target.disposeBrowserContext', { browserContextId: context }).catch(() => {});
  await fs.writeFile(path.join(out, 'logs', 'calendar-midnight.json'), JSON.stringify({ checks, observations }, null, 2));
  console.log(JSON.stringify(checks)); ws.close();
  if (checks.some(x => x.result !== 'PASS')) process.exitCode = 1;
}
