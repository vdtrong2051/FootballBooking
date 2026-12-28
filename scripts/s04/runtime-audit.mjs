// Local CDP audit. Credentials are supplied by the process and never written to output.
import fs from 'node:fs/promises';
import path from 'node:path';

const base = new URL(process.env.S04_AUDIT_URL || 'http://127.0.0.1:5148');
const cdp = new URL('http://127.0.0.1:9228');
if (base.hostname !== '127.0.0.1' || !['5148', '5149'].includes(base.port)) throw Error('Local audit only');
const out = process.env.S04_AUDIT_OUTPUT;
if (!out) throw Error('Missing output directory');
await fs.mkdir(path.join(out, 'screenshots'), { recursive: true });
const endpoint = await (await fetch(new URL('/json/version', cdp))).json();
const ws = new WebSocket(endpoint.webSocketDebuggerUrl);
await new Promise((resolve, reject) => { ws.onopen = resolve; ws.onerror = reject; });
let next = 0;
const pending = new Map(), pages = new Map();
ws.onmessage = ({ data }) => {
  const m = JSON.parse(data);
  if (m.id) {
    const p = pending.get(m.id);
    if (p) { pending.delete(m.id); m.error ? p.reject(Error(m.error.message)) : p.resolve(m.result); }
    return;
  }
  const page = pages.get(m.sessionId);
  if (!page) return;
  if (m.method === 'Runtime.exceptionThrown') page.errors.push('javascript-exception');
  if (m.method === 'Network.loadingFailed' && !m.params.canceled) page.errors.push(m.params.errorText);
  if (m.method === 'Network.responseReceived' && m.params.type === 'Document') page.status = m.params.response.status;
  if (m.method === 'Network.responseReceived' && m.params.response.status >= 500) page.errors.push('http-' + m.params.response.status);
  if (m.method === 'Page.javascriptDialogOpening') {
    page.dialog = m.params.message.match(/\b[0-9]{6}\b/)?.[0] || null;
    void send('Page.handleJavaScriptDialog', { accept: true }, m.sessionId).catch(() => {});
  }
};
function send(method, params = {}, sessionId) {
  return new Promise((resolve, reject) => {
    const id = ++next;
    pending.set(id, { resolve, reject });
    ws.send(JSON.stringify({ id, method, params, ...(sessionId ? { sessionId } : {}) }));
  });
}
const delay = ms => new Promise(resolve => setTimeout(resolve, ms));
async function evaluate(p, expression) {
  const result = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }, p.id);
  if (result.exceptionDetails) throw Error('Page evaluation failed');
  return result.result.value;
}
async function newPage() {
  const { browserContextId } = await send('Target.createBrowserContext');
  const { targetId } = await send('Target.createTarget', { url: 'about:blank', browserContextId });
  const { sessionId } = await send('Target.attachToTarget', { targetId, flatten: true });
  const p = { id: sessionId, context: browserContextId, errors: [], status: 0, dialog: null };
  pages.set(sessionId, p);
  for (const method of ['Page.enable', 'Runtime.enable', 'Network.enable']) await send(method, {}, p.id);
  return p;
}
async function resize(p, width, height = 900) {
  await send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 1, mobile: false }, p.id);
}
async function ready(p) {
  for (let i = 0; i < 80; i++) {
    await delay(100);
    try { if (await evaluate(p, 'document.readyState === "complete"')) { await delay(200); return; } } catch {}
  }
  throw Error('Navigation timed out');
}
async function go(p, route) {
  p.errors = []; p.status = 0; p.dialog = null;
  await send('Page.navigate', { url: new URL(route, base).href }, p.id);
  await delay(150);
  await ready(p);
}
async function submit(p, selector, values) {
  await evaluate(p, `(() => {
    const form = document.querySelector(${JSON.stringify(selector)});
    if (!form) throw Error('Form missing');
    const values = ${JSON.stringify(values)};
    for (const [key, value] of Object.entries(values)) {
      const input = form.elements.namedItem(key);
      if (!input) throw Error('Field missing');
      input.value = value;
      input.dispatchEvent(new Event('input', { bubbles: true }));
    }
    form.requestSubmit();
  })()`).catch(() => {});
  await delay(350);
  await ready(p);
}
async function login(kind, key) {
  const p = await newPage();
  await resize(p, 1440);
  if (kind === 'guest') return p;
  const admin = kind === 'owner' || kind === 'staff';
  await go(p, admin ? '/admin/login' : '/account/login');
  const email = kind === 'owner' ? 's04.owner@example.com' : `s04.${key}@example.com`;
  const password = kind === 'owner' ? process.env.S04_OWNER_PASSWORD : process.env['S04_PASSWORD_' + key];
  if (!password) throw Error('Missing audit password');
  await submit(p, 'form', admin ? { Email: email, Password: password } : { Identifier: email, Password: password });
  const loginPath = await evaluate(p, 'location.pathname');
  if (loginPath.includes('login')) throw Error(kind + ' login failed');
  return p;
}
const measure = `(() => {
  const rect = el => { const r = el.getBoundingClientRect(); return {x: Math.round(r.x), y: Math.round(r.y), width: Math.round(r.width), height: Math.round(r.height), right: Math.round(r.right)}; };
  const visible = el => { const r = el.getBoundingClientRect(), s = getComputedStyle(el); return r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none'; };
  const buttons = [...document.querySelectorAll('button, .fb-button, .fc-button')].filter(visible).map(el => {
    const r = rect(el), s = getComputedStyle(el), range = document.createRange();
    range.selectNodeContents(el);
    const lines = new Set([...range.getClientRects()].filter(x => x.width > 2 && x.height > 2).map(x => Math.round(x.top))).size;
    return { text: (el.innerText || '').trim().replace(/\\s+/g,' ').slice(0,80), className: String(el.className).slice(0,120),
      ...r, padding: s.padding, lineHeight: s.lineHeight, lines, parent: el.parentElement ? rect(el.parentElement) : null };
  });
  const events = [...document.querySelectorAll('.fc-timegrid-event, .fc-daygrid-event')].filter(visible).map(el => {
    const box = rect(el), content = el.querySelector('.fb-schedule-event-content'), cr = content ? rect(content) : box;
    const labels = [...el.querySelectorAll('.fb-schedule-event-time,.fb-schedule-event-name,.fb-schedule-event-detail,.fb-schedule-event-compact span,.fb-schedule-event-compact strong,.fb-schedule-event-time-only')]
      .filter(visible).map(rect);
    const verticalOverflow = labels.some(label => label.y < box.y - 2 || label.y + label.height > box.y + box.height + 2);
    return { ...box, contentRight: cr.right, verticalOverflow,
      overflow: cr.x < box.x - 2 || cr.right > box.right + 2 || verticalOverflow };
  });
  const controls = [...document.querySelectorAll('input:not([type=hidden]),select,textarea')].filter(visible);
  const unlabeled = controls.filter(el => !el.labels?.length && !el.getAttribute('aria-label') && !el.getAttribute('aria-labelledby')).length;
  const ids = [...document.querySelectorAll('[id]')].map(x => x.id);
  const duplicateIds = ids.length - new Set(ids).size;
  return { finalPath: location.pathname, width: innerWidth, documentWidth: document.documentElement.scrollWidth,
    viewportWidth: document.documentElement.clientWidth, bodyWidth: document.body.scrollWidth,
    headings: document.querySelectorAll('h1').length, unlabeled, duplicateIds, buttons, events };
})()`;
async function screenshot(p, name) {
  // Redact synthetic contact details and any OTP nodes before saving a visible image.
  await evaluate(p, `(() => {
    document.querySelectorAll('[data-demo-otp]').forEach(e => e.remove());
    const w = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT); let n;
    while (n = w.nextNode()) if (!['SCRIPT','STYLE'].includes(n.parentElement?.tagName))
      n.textContent = n.textContent.replace(/[A-Z0-9._%+-]+@[A-Z0-9.-]+\\.[A-Z]{2,}/gi, '[đã ẩn]').replace(/\\b0[35789]\\d{8}\\b/g, '[đã ẩn]');
    document.querySelectorAll('input[type=password]').forEach(e => e.value = '');
  })()`);
  const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: false }, p.id);
  await fs.writeFile(path.join(out, 'screenshots', name + '.png'), Buffer.from(shot.data, 'base64'));
}
const records = [];
const widths = [360,390,768,1024,1120,1280,1440,1920];
async function audit(p, role, routes, sizes = widths) {
  for (const route of routes) for (const width of sizes) {
    try {
      await resize(p, width, width < 500 ? 844 : 900);
      await go(p, route);
      if (route.includes('schedule')) await delay(700);
      const data = await evaluate(p, measure);
      let shot = '';
      if ([390,1440].includes(width) && (route.includes('schedule') || route.includes('reports') ||
          route.includes('bookings') || route.includes('payments') || route === '/contact')) {
        shot = role + '-' + route.split('?')[0].replace(/[^a-z0-9]+/gi,'-').replace(/^-|-$/g,'') + '-' + width;
        if (route.includes('2026-11')) shot += '-nov';
        if (route.includes('2026-12')) shot += '-dec';
        await screenshot(p, shot);
      }
      records.push({ role, route, status: p.status, ...data, errors: [...p.errors], screenshot: shot });
    } catch (error) {
      records.push({ role, route, width, error: error.message });
    }
  }
}
try {
  const owner = await login('owner');
  if (process.env.S04_EXTENDED === '1') {
    const discover = async (page, route, pattern) => {
      await go(page, route);
      return await evaluate(page, `[...document.querySelectorAll('a[href]')].map(a => new URL(a.href).pathname).find(p => ${pattern}.test(p)) || null`);
    };
    const extra = ['/admin/bookings/create','/admin/fields/create','/admin/services/create',
      '/admin/promotions/create','/admin/staff/create'];
    for (const [list, pattern] of [
      ['/admin/bookings','/^\\/admin\\/bookings\\/[0-9a-f-]{36}$/i'],
      ['/admin/fields','/^\\/admin\\/fields\\/[0-9a-f-]{36}$/i'],
      ['/admin/fields','/^\\/admin\\/fields\\/[0-9a-f-]{36}\\/edit$/i'],
      ['/admin/services','/^\\/admin\\/services\\/[0-9a-f-]{36}\\/edit$/i'],
      ['/admin/promotions','/^\\/admin\\/promotions\\/[0-9a-f-]{36}\\/edit$/i'],
      ['/admin/staff','/^\\/admin\\/staff\\/[0-9a-f-]{36}\\/edit$/i']]) {
      const route = await discover(owner, list, pattern); if (route) extra.push(route);
    }
    await audit(owner, 'owner', [...new Set(extra)], [390,1024,1440]);
    const guest = await login('guest');
    const field = await discover(guest, '/fields', '/^\\/fields\\/[^/]+$/i');
    await audit(guest, 'guest', ['/Home/Privacy', ...(field ? [field] : []), '/booking/pay/S04-20261229-01'], [390,1024,1440]);
    const customer = await login('customer', 'customer02');
    const recurring = await discover(customer, '/account/recurring', '/^\\/account\\/recurring\\/[0-9a-f-]{36}$/i');
    await audit(customer, 'customer02', ['/account/recurring','/account/recurring/create', ...(recurring ? [recurring] : [])], [390,1024,1440]);
    for (const page of [owner,guest,customer]) await send('Target.disposeBrowserContext', { browserContextId: page.context });
  } else {
  await audit(owner, 'owner', ['/admin/dashboard','/admin/schedule?date=2026-11-17',
    '/admin/schedule?date=2026-12-16','/admin/bookings','/admin/payments','/admin/fields',
    '/admin/zones','/admin/services','/admin/promotions','/admin/reports?from=2026-11-01&to=2026-11-30',
    '/admin/reports?from=2026-12-01&to=2026-12-28','/admin/staff']);
  const guest = await login('guest');
  await audit(guest, 'guest', ['/','/fields','/booking','/booking/lookup','/services','/promotions',
    '/contact','/account/login','/account/register','/booking/manage/guest/S04-20261229-01']);
  for (const key of ['customer01','customer02','customer03','customer04','customer05']) {
    const customer = await login('customer', key);
    await audit(customer, key, ['/account','/account/bookings?page=2','/account/payments?ledgerPage=2',
      '/account/profile','/account/security','/account/change-phone','/account/help'],
      key === 'customer01' ? widths : [390,1440]);
    await send('Target.disposeBrowserContext', { browserContextId: customer.context });
  }
  for (const key of ['staff01','staff02']) {
    const staff = await login('staff', key);
    await audit(staff, key, ['/admin/schedule?date=2026-11-17','/admin/payments','/admin/bookings',
      '/admin/fields','/admin/reports','/admin/staff'], [390,1024,1440]);
    await send('Target.disposeBrowserContext', { browserContextId: staff.context });
  }
  await send('Target.disposeBrowserContext', { browserContextId: owner.context });
  await send('Target.disposeBrowserContext', { browserContextId: guest.context });
  }
} finally {
  const suffix = process.env.S04_EXTENDED === '1' ? '-extended' : '';
  await fs.writeFile(path.join(out, 'logs', 'runtime-audit' + suffix + '.json'), JSON.stringify(records));
  const csv = value => '"' + String(value ?? '').replaceAll('"','""') + '"';
  const header = ['Role','Route','Width','Status','FinalPath','DocumentWidth','ViewportWidth','BodyWidth','H1',
    'UnlabeledControls','DuplicateIds','CalendarEvents','EventOverflow','WrappedButtons','Errors','Screenshot','Result'];
  const lines = records.map(r => {
    const wrapped = (r.buttons || []).filter(b => b.lines > 1 && !b.className.includes('payment-choice')).length;
    const overflow = (r.events || []).filter(e => e.overflow).length;
    const fail = r.error || r.status !== 200 || r.documentWidth > r.viewportWidth + 1 || r.unlabeled || r.duplicateIds || overflow || r.errors?.length;
    return [r.role,r.route,r.width,r.status,r.finalPath,r.documentWidth,r.viewportWidth,r.bodyWidth,r.headings,
      r.unlabeled,r.duplicateIds,r.events?.length,overflow,wrapped,r.error || r.errors?.join('|'),r.screenshot,fail ? 'REVIEW' : 'PASS'].map(csv).join(',');
  });
  await fs.writeFile(path.join(out, 'RESPONSIVE_REGRESSION' + suffix + '.csv'), header.map(csv).join(',') + '\n' + lines.join('\n') + '\n');
  console.log('Recorded ' + records.length + ' local route-width observations.');
  ws.close();
}
