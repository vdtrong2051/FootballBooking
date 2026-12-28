// Calendar and financial browser checks against the isolated local demo.
import fs from 'node:fs/promises';
import path from 'node:path';

const out = process.env.S04_AUDIT_OUTPUT, password = process.env.S04_OWNER_PASSWORD;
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
  const m = JSON.parse(data);
  if (!m.id) return;
  const p = pending.get(m.id); pending.delete(m.id);
  if (p) m.error ? p.reject(Error(m.error.message)) : p.resolve(m.result);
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
  await send('Page.navigate', { url: 'http://127.0.0.1:5148' + route });
  await sleep(400); await waitFor('document.readyState === "complete"');
}
function check(name, ok) { checks.push({ check: name, result: ok ? 'PASS' : 'FAIL' }); }
async function resize(width) {
  await send('Emulation.setDeviceMetricsOverride', { width, height: width < 500 ? 844 : 900, deviceScaleFactor: 1, mobile: false });
  await sleep(400);
}
async function view(button, selector) {
  await evaluate("document.querySelector('." + button + "').click()");
  await waitFor("!!document.querySelector('." + selector + "')");
  await sleep(700);
}
async function screenshot(name) {
  await evaluate(`(() => {
    const w=document.createTreeWalker(document.body,NodeFilter.SHOW_TEXT); let n;
    while(n=w.nextNode()) if(!['SCRIPT','STYLE'].includes(n.parentElement?.tagName))
      n.textContent=n.textContent.replace(/[A-Z0-9._%+-]+@[A-Z0-9.-]+\\.[A-Z]{2,}/gi,'[đã ẩn]')
        .replace(/\\b0[35789]\\d{8}\\b/g,'[đã ẩn]');
    return true;
  })()`);
  const image = await send('Page.captureScreenshot', { format: 'png' });
  await fs.writeFile(path.join(out, 'screenshots', name + '.png'), Buffer.from(image.data, 'base64'));
}
const geometry = `(() => {
  const cal=document.querySelector('#admin-schedule-calendar');
  const rect=e=>{const r=e.getBoundingClientRect();return {x:r.x,y:r.y,width:r.width,height:r.height,right:r.right};};
  const bounds=rect(cal);
  const events=[...cal.querySelectorAll('.fc-timegrid-event')].map(e=>{
    const r=rect(e), col=e.closest('.fc-timegrid-col'), c=col?rect(col):bounds;
    const content=e.querySelector('.fb-schedule-event-content'), t=content?rect(content):r;
    return {within:r.x>=c.x-2&&r.right<=c.right+2&&t.x>=r.x-2&&t.right<=r.right+2};
  });
  const columns=[...cal.querySelectorAll('.fc-timegrid-col[data-date]')].map(e=>{
    const header=cal.querySelector('th[data-date="'+e.dataset.date+'"]');
    if(!header)return false; const a=rect(e),b=rect(header);return Math.abs(a.x-b.x)<=2&&Math.abs(a.width-b.width)<=2;
  });
  return {width:Math.round(bounds.width),events:events.length,within:events.every(e=>e.within),
    aligned:columns.length>0&&columns.every(Boolean),documentWidth:document.documentElement.scrollWidth,viewport:innerWidth};
})()`;
try {
  context = (await send('Target.createBrowserContext', {}, undefined)).browserContextId;
  const target = await send('Target.createTarget', { url: 'about:blank', browserContextId: context }, undefined);
  session = (await send('Target.attachToTarget', { targetId: target.targetId, flatten: true }, undefined)).sessionId;
  for (const method of ['Page.enable','Runtime.enable']) await send(method);
  await resize(1440); await go('/admin/login');
  await evaluate(`(() => { const f=document.querySelector('form'); f.elements.Email.value='s04.owner@example.com';
    f.elements.Password.value=${JSON.stringify(password)}; f.requestSubmit(); })()`).catch(() => {});
  await waitFor("location.pathname === '/admin/dashboard'");
  await go('/admin/schedule?date=2026-11-17');
  await waitFor("document.querySelectorAll('.fc-timegrid-event').length > 0");
  observations.week = await evaluate(geometry);
  check('week-events-and-alignment', observations.week.events > 0 && observations.week.within && observations.week.aligned);
  await screenshot('calendar-week-1440');
  await view('fc-timeGridDay-button', 'fc-timeGridDay-view');
  observations.day = await evaluate(geometry);
  check('day-events-and-alignment', observations.day.events > 0 && observations.day.within && observations.day.aligned);
  await screenshot('calendar-day-1440');
  await view('fc-dayGridMonth-button', 'fc-dayGridMonth-view');
  check('month-events', await evaluate("document.querySelectorAll('.fc-daygrid-event').length > 0"));
  await screenshot('calendar-month-1440');
  await evaluate("document.querySelector('.fc-next-button').click()");
  await sleep(400);
  await evaluate("document.querySelector('.fc-prev-button').click()");
  await view('fc-timeGridWeek-button', 'fc-timeGridWeek-view');
  await waitFor("document.querySelectorAll('.fc-timegrid-event').length > 0");
  const api = await evaluate(`(async () => {
    const r=await fetch('/admin/api/schedule/events?start=2026-11-17&end=2026-11-18');
    const all=(await r.json()).filter(e=>e.url);
    const overlap=all.some((a,i)=>all.some((b,j)=>j>i&&a.extendedProps.fieldId!==b.extendedProps.fieldId&&a.start<b.end&&b.start<a.end));
    const field=all[0]?.extendedProps.fieldId;
    const filtered=await (await fetch('/admin/api/schedule/events?start=2026-11-17&end=2026-11-18&fieldId='+field+'&status=5')).json();
    return {count:all.length,fields:new Set(all.map(e=>e.extendedProps.fieldId)).size,overlap,
      filterCount:filtered.length,filterMatches:filtered.every(e=>e.extendedProps.fieldId===field&&e.extendedProps.status==='Đã hoàn thành')};
  })()`);
  observations.api = api;
  check('real-cross-field-overlap', api.count > 1 && api.fields > 1 && api.overlap);
  check('field-status-filter', api.filterCount > 0 && api.filterMatches);
  await resize(1024);
  await evaluate("document.querySelector('[data-sidebar-toggle]')?.click()");
  await sleep(600); observations.expanded = await evaluate(geometry);
  await evaluate("document.querySelector('[data-sidebar-toggle]')?.click()");
  await sleep(600); observations.collapsed = await evaluate(geometry);
  check('sidebar-resize-alignment', observations.expanded.width !== observations.collapsed.width
    && observations.expanded.within && observations.collapsed.within
    && observations.expanded.aligned && observations.collapsed.aligned);
  await go('/admin/schedule?date=2026-11-17');
  await waitFor("document.querySelectorAll('.fc-timegrid-event').length > 0");
  await screenshot('calendar-week-1024');
  const times = {};
  for (const zone of ['Asia/Ho_Chi_Minh','UTC','America/New_York']) {
    await send('Emulation.setTimezoneOverride', { timezoneId: zone });
    await go('/admin/schedule?date=2026-11-17');
    await waitFor("document.querySelectorAll('.fc-timegrid-event').length > 0");
    times[zone] = await evaluate("[...document.querySelectorAll('.fb-schedule-event-time')].map(e=>e.textContent.trim()).sort().join('|')");
  }
  observations.timezones = times;
  check('business-wall-time-across-timezones', Object.values(times).every(Boolean) && new Set(Object.values(times)).size === 1);
  await evaluate("document.querySelector('.fc-timegrid-event[href]')?.click()").catch(() => {});
  await waitFor("location.pathname.startsWith('/admin/bookings/')");
  check('event-detail-navigation', true);
  await send('Emulation.setTimezoneOverride', { timezoneId: 'Asia/Ho_Chi_Minh' });
  await resize(390); await go('/admin/schedule?date=2026-11-17');
  await waitFor("document.querySelectorAll('.fc-timegrid-event').length > 0");
  observations.mobile = await evaluate(geometry);
  check('mobile-calendar', observations.mobile.within && observations.mobile.aligned
    && observations.mobile.documentWidth <= observations.mobile.viewport + 1);
  await screenshot('calendar-day-390');
  const reports = await evaluate(`(async () => {
    const rows={};
    for(const [period,from,to] of [['nov','2026-11-01','2026-11-30'],['dec','2026-12-01','2026-12-28']]) {
      const a=await (await fetch('/admin/api/dashboard/revenue?from='+from+'&to='+to)).json();
      const b=await (await fetch('/admin/api/dashboard/revenue-waterfall?from='+from+'&to='+to)).json();
      const steps=b.datasets[0].waterfallSteps;
      rows[period]={daily:a.datasets[0].waterfallSteps.find(s=>s.isTotal).end,
        waterfall:steps.find(s=>s.isTotal).end,bridge:steps.filter(s=>!s.isTotal).reduce((n,s)=>n+s.delta,0)};
    }
    return rows;
  })()`);
  observations.reports = reports;
  for (const [period, row] of Object.entries(reports))
    check('report-bridge-' + period, row.daily === row.waterfall && row.waterfall === row.bridge);
} catch (error) {
  checks.push({ check: 'calendar-audit', result: 'ERROR', detail: error.message });
} finally {
  if (context) await send('Target.disposeBrowserContext', { browserContextId: context }, undefined).catch(() => {});
  await fs.writeFile(path.join(out, 'logs', 'calendar-financial.json'), JSON.stringify({ checks, observations }, null, 2));
  console.log(JSON.stringify(checks)); ws.close();
}
