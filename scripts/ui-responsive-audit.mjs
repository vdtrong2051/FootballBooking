import fs from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

// Run against an already running local app and Chromium debugging endpoint.
const base = new URL(process.env.UI_AUDIT_URL || 'http://127.0.0.1:5148');
const debuggerUrl = new URL(process.env.UI_AUDIT_CDP || 'http://127.0.0.1:9228');
for (const url of [base, debuggerUrl]) {
  if (!['localhost', '127.0.0.1', '[::1]'].includes(url.hostname) || url.protocol !== 'http:') {
    throw new Error('UI audit requires local HTTP endpoints.');
  }
}

// This function runs in the page. It records geometry without collecting input values.
export function measurePage() {
  const rect = element => {
    const r = element.getBoundingClientRect();
    return { x: Math.round(r.x), y: Math.round(r.y), width: Math.round(r.width), height: Math.round(r.height) };
  };
  const visible = el => {
    const s = getComputedStyle(el), r = el.getBoundingClientRect();
    return s.visibility !== 'hidden' && s.display !== 'none' && r.width > 0 && r.height > 0;
  };
  const buttons = [...document.querySelectorAll('.fb-button, button, .fc-button, [role="button"]')]
    .filter(visible).map(el => {
      const style = getComputedStyle(el), box = rect(el);
      const text = (el.innerText || '').trim().replace(/\s+/g, ' ');
      const category = el.matches('.fc-button') ? 'calendar' : !text ? 'icon' :
        el.matches('.min-h-9, .fb-button.text-xs') ? 'compact' :
        el.matches('.fb4b-method-button, .fb4b-payment-choice') ? 'specialized' : 'standard';
      const walker = document.createTreeWalker(el, NodeFilter.SHOW_TEXT);
      let node, lines = 0;
      while ((node = walker.nextNode())) {
        if (!node.textContent.trim() || !node.parentElement || !visible(node.parentElement)) continue;
        const range = document.createRange(); range.selectNodeContents(node);
        const ys = [...range.getClientRects()].filter(r => r.width > 0).map(r => Math.round(r.top));
        lines = Math.max(lines, new Set(ys).size);
      }
      const limits = { compact: [32, 40], standard: [40, 48], icon: [32, 48], calendar: [32, 48] };
      const range = limits[category];
      const reasons = [];
      if (range && (box.height < range[0] || box.height > range[1])) reasons.push('height');
      if (category !== 'specialized' && lines > 1) reasons.push('wrapped');
      const parent = el.parentElement;
      return { text, className: el.className?.toString(), category, ...box, padding: style.padding,
        lineHeight: style.lineHeight, lines, parent: parent ? rect(parent) : null,
        result: reasons.length ? 'FAIL' : 'PASS', reasons: reasons.join('|') };
    });
  const calendar = document.querySelector('#admin-schedule-calendar');
  const events = [...document.querySelectorAll('.fc-timegrid-event, .fc-daygrid-event')].filter(visible).map(el => ({
    box: rect(el), text: !!el.textContent.trim(),
    content: el.querySelector('.fb-schedule-event-content') ? rect(el.querySelector('.fb-schedule-event-content')) : null
  }));
  const panel = document.querySelector('.fb4c-ops-panel');
  const sidebar = document.querySelector('.fb4c-sidebar');
  return { path: location.pathname, width: innerWidth, documentWidth: document.documentElement.scrollWidth,
    viewportWidth: document.documentElement.clientWidth, h1: document.querySelectorAll('h1').length,
    calendar: calendar ? rect(calendar) : null, panel: panel ? rect(panel) : null,
    sidebar: sidebar ? rect(sidebar) : null, events, buttons };
}

export function checkSchedule1024(page) {
  const failures = [];
  for (const button of page.buttons.filter(b => b.className.includes('fb-button'))) {
    if (button.lines > 1 || (button.category === 'standard' && button.height > 48)) {
      failures.push(`Button geometry: ${button.text}`);
    }
  }
  if (page.calendar && page.panel && page.panel.y < page.calendar.y &&
      page.panel.x < page.calendar.x + page.calendar.width) failures.push('Operations panel precedes calendar');
  return failures;
}

async function main() {
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
const endpoint = await (await fetch(new URL('/json/list', debuggerUrl))).json();
const target = endpoint.find(t => t.type === 'page' && (!process.env.UI_AUDIT_TARGET_ID || t.id === process.env.UI_AUDIT_TARGET_ID));
if (!target) throw new Error('No Chromium page target.');
const ws = new WebSocket(target.webSocketDebuggerUrl);
await new Promise((resolve, reject) => { ws.onopen = resolve; ws.onerror = reject; });
let id = 0, loads = 0;
const pending = new Map(), errors = [];
ws.onmessage = ({ data }) => {
  const message = JSON.parse(data);
  if (message.id) {
    const p = pending.get(message.id);
    if (p) { pending.delete(message.id); message.error ? p.reject(message.error) : p.resolve(message.result); }
  } else if (message.method === 'Page.loadEventFired') loads++;
  else if (message.method === 'Runtime.exceptionThrown') errors.push('JavaScript exception');
  else if (message.method === 'Network.loadingFailed' && !message.params.canceled) errors.push(message.params.errorText);
};
function send(method, params = {}) {
  return new Promise((resolve, reject) => {
    const key = ++id; pending.set(key, { resolve, reject });
    ws.send(JSON.stringify({ id: key, method, params }));
  });
}
async function evaluate(expression) {
  const result = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
  if (result.exceptionDetails) throw new Error('Page evaluation failed.');
  return result.result.value;
}
async function navigate(route) {
  const previous = loads;
  await send('Page.navigate', { url: new URL(route, base).href });
  for (let i = 0; i < 80; i++) {
    await sleep(100);
    if (loads > previous) break;
  }
  if (loads === previous) throw new Error('Page load timed out: ' + route);
  await sleep(200);
}
async function resize(width) {
  await send('Emulation.setDeviceMetricsOverride', { width, height: 900, deviceScaleFactor: 1, mobile: false });
  await sleep(100);
}
const output = process.env.UI_AUDIT_OUTPUT;
if (!output) throw new Error('Set UI_AUDIT_OUTPUT to an evidence directory.');
await fs.mkdir(output, { recursive: true });
async function screenshot(name) {
  const shot = await send('Page.captureScreenshot', { format: 'png' });
  await fs.writeFile(path.join(output, name + '.png'), Buffer.from(shot.data, 'base64'));
}
await send('Page.enable'); await send('Runtime.enable'); await send('Network.enable');
if (process.env.UI_AUDIT_EMAIL && process.env.UI_AUDIT_PASSWORD) {
  await navigate('/admin/login');
  if (await evaluate("!!document.querySelector('#Email')")) {
    await evaluate(`document.querySelector('#Email').value=${JSON.stringify(process.env.UI_AUDIT_EMAIL)};` +
      `document.querySelector('#Password').value=${JSON.stringify(process.env.UI_AUDIT_PASSWORD)};document.querySelector('form').requestSubmit()`);
    await sleep(1200);
  }
  if (!(await evaluate('location.pathname')).startsWith('/admin/dashboard')) throw new Error('Local admin login failed.');
}
const mode = process.argv[2] || 'after';
const requestedWidths = process.env.UI_AUDIT_WIDTHS?.split(',').map(Number);
if (requestedWidths?.some(width => !Number.isInteger(width) || width < 320 || width > 3840)) {
  throw new Error('UI_AUDIT_WIDTHS must contain valid viewport widths.');
}
const widths = requestedWidths || (mode === 'before' ? [1024] : [360, 390, 639, 640, 767, 768, 1023, 1024, 1119, 1120, 1279, 1280, 1440, 1920]);
const routes = mode === 'before' ? ['/admin/schedule?date=2026-11-16', '/admin/fields', '/booking'] :
  mode === 'schedule' ? ['/admin/schedule?date=2027-01-05', '/admin/schedule?date=2026-11-16'] :
  mode === 'payments' ? ['/admin/payments'] :
  mode === 'guest' ? ['/', '/fields', '/services', '/promotions', '/booking', '/booking/lookup', '/contact', '/account/login', '/account/register'] :
  mode === 'customer' ? ['/account', '/account/bookings', '/account/payments', '/account/profile', '/account/security', '/account/help', '/booking'] : [
  '/admin/schedule?date=2027-01-05', '/admin/schedule?date=2026-11-16', '/admin/dashboard', '/admin/bookings', '/admin/bookings/create', '/admin/payments', '/admin/fields', '/admin/fields/create',
  '/admin/zones', '/admin/services', '/admin/promotions', '/admin/reports', '/admin/staff',
  '/booking', '/booking/lookup', '/contact', '/account/login', '/account/register', '/account/bookings'
];
const requestedRoutes = process.env.UI_AUDIT_ROUTES?.split(',');
if (requestedRoutes?.some(route => !routes.includes(route))) throw new Error('UI_AUDIT_ROUTES must use routes for the selected audit mode.');
const results = [];
for (const route of requestedRoutes || routes) {
  const selected = requestedWidths || route.startsWith('/admin/schedule') || mode === 'before' ? widths : [360, 390, 768, 1024, 1120, 1280, 1440, 1920];
  for (const width of selected) {
    await resize(width); await navigate(route);
    if (route.startsWith('/admin/schedule')) await sleep(400);
    const result = await evaluate(`(${measurePage.toString()})()`);
    const shot = `${route.replace('?date=', '-').replaceAll('/', '-')}-${width}`;
    const capture = (mode === 'guest' && [360, 390, 1024].includes(width)) ||
      ([390, 1024, 1440].includes(width) && (route.startsWith('/admin/schedule') || width === 1024));
    if (capture) await screenshot(shot);
    results.push({ route, screenshot: capture ? shot + '.png' : '', ...result });
  }
}
await fs.writeFile(path.join(output, 'measurements.json'), JSON.stringify({ results, errors }, null, 2));
if (mode !== 'before') {
  const failures = results.filter(p => p.route.startsWith('/admin/schedule') && p.width === 1024)
    .flatMap(checkSchedule1024);
  if (failures.length) { console.error(failures.join('\n')); process.exitCode = 1; }
}
ws.close();
}
if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) await main();
