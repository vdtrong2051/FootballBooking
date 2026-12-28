// Browser-only checks against the isolated S04 application. No credentials or OTPs are saved.
import fs from 'node:fs/promises';
import path from 'node:path';
import { randomInt, randomUUID } from 'node:crypto';

const out = process.env.S04_AUDIT_OUTPUT;
const access = process.env.S04_DEMO_ACCESS;
if (!out || !access || access.length < 32) throw Error('Missing protected audit configuration');
const endpoint = await (await fetch('http://127.0.0.1:9228/json/version')).json();
const ws = new WebSocket(endpoint.webSocketDebuggerUrl);
await new Promise((resolve, reject) => { ws.onopen = resolve; ws.onerror = reject; });
let next = 0;
const pending = new Map(), pages = new Map(), results = [];
function send(method, params = {}, sessionId) {
  return new Promise((resolve, reject) => {
    const id = ++next;
    pending.set(id, { resolve, reject });
    ws.send(JSON.stringify({ id, method, params, ...(sessionId ? { sessionId } : {}) }));
  });
}
ws.onmessage = ({ data }) => {
  const m = JSON.parse(data);
  if (m.id) {
    const p = pending.get(m.id); pending.delete(m.id);
    if (p) m.error ? p.reject(Error(m.error.message)) : p.resolve(m.result);
    return;
  }
  const page = pages.get(m.sessionId);
  if (page && m.method === 'Network.responseReceived' && m.params.type === 'Document') {
    page.trace.push({ path: new URL(m.params.response.url).pathname, status: m.params.response.status });
  }
  if (page && m.method === 'Page.javascriptDialogOpening') {
    page.code = m.params.message.match(/\b\d{6}\b/)?.[0] ?? null;
    page.alerts++;
    void send('Page.handleJavaScriptDialog', { accept: true }, m.sessionId);
  }
};
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
function check(name, ok) { results.push({ check: name, result: ok ? 'PASS' : 'FAIL' }); }
async function evaluate(p, expression) {
  const r = await send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true }, p.id);
  if (r.exceptionDetails) throw Error('Browser evaluation failed');
  return r.result.value;
}
async function newPage(port) {
  const { browserContextId } = await send('Target.createBrowserContext');
  const { targetId } = await send('Target.createTarget', { url: 'about:blank', browserContextId });
  const { sessionId } = await send('Target.attachToTarget', { targetId, flatten: true });
  const p = { id: sessionId, context: browserContextId, port, code: null, alerts: 0, trace: [] };
  pages.set(sessionId, p);
  for (const method of ['Page.enable','Runtime.enable','Network.enable']) await send(method, {}, p.id);
  await send('Emulation.setDeviceMetricsOverride', { width: 1440, height: 900, deviceScaleFactor: 1, mobile: false }, p.id);
  return p;
}
async function settle(p) {
  await sleep(600);
  for (let i = 0; i < 100; i++) {
    try { if (await evaluate(p, 'document.readyState === "complete"')) { await sleep(150); return; } } catch {}
    await sleep(100);
  }
  throw Error('Navigation timed out');
}
async function go(p, route) {
  await send('Page.navigate', { url: 'http://127.0.0.1:' + p.port + route }, p.id);
  await settle(p);
}
async function submit(p, selector, values) {
  p.trace = [];
  await evaluate(p, `(() => {
    const form = document.querySelector(${JSON.stringify(selector)});
    if (!form) throw Error('Form missing');
    for (const [key, value] of Object.entries(${JSON.stringify(values)})) {
      const field = form.elements.namedItem(key);
      if (!field) throw Error('Field missing');
      field.value = value;
      field.dispatchEvent(new Event('input', { bubbles: true }));
    }
    form.requestSubmit();
  })()`).catch(() => {});
  await settle(p);
}
async function isPath(p, prefix) { return evaluate(p, `location.pathname.startsWith(${JSON.stringify(prefix)})`); }
async function authorize(p) {
  await go(p, '/demo-access');
  await submit(p, 'form', { accessKey: access });
  check('demo-access-authorized', await evaluate(p, "location.pathname === '/'"));
}
async function shot(p, name) {
  // Redact displayed contacts and any test identifiers before capturing.
  await evaluate(p, `(() => {
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT); let n;
    while (n = walker.nextNode()) if (!['SCRIPT','STYLE'].includes(n.parentElement?.tagName))
      n.textContent = n.textContent.replace(/[A-Z0-9._%+-]+@[A-Z0-9.-]+\\.[A-Z]{2,}/gi,'[đã ẩn]')
        .replace(/\\b0[35789]\\d{8}\\b/g,'[đã ẩn]');
    document.querySelectorAll('input[type=password],input[name=phone],input[name=PhoneNumber]').forEach(e => e.value = '');
  })()`);
  const data = await send('Page.captureScreenshot', { format: 'png' }, p.id);
  await fs.writeFile(path.join(out, 'screenshots', name + '.png'), Buffer.from(data.data, 'base64'));
}
const phone = () => '099' + String(randomInt(1000000, 9999999));
try {
  if (process.env.S04_GUEST_MODAL_ONLY !== '1') {
  const p = await newPage(5149);
  const password = 'Aa1!' + randomUUID();
  const email = 's04.otp.' + randomUUID() + '@example.com';
  const registration = { FullName: 'Khách thử nghiệm S04', PhoneNumber: phone(), Email: email,
    Password: password, ConfirmPassword: password };
  await go(p, '/account/register');
  if (process.env.S04_OTP_ONLY !== '1') {
  const denied = await evaluate(p, `(async () => {
    const f = document.querySelector('form'); const data = new FormData(f);
    for (const [k,v] of Object.entries(${JSON.stringify(registration)})) data.set(k,v);
    const r = await fetch(f.action, { method:'POST', body:data, redirect:'manual' });
    return r.status;
  })()`);
  check('unauthorized-demo-registration-denied', denied === 403);
  }
  await go(p, '/demo-access');
  const cache = await evaluate(p, `fetch('/demo-access').then(r => r.headers.get('cache-control'))`);
  check('demo-access-no-store', cache?.includes('no-store'));
  await submit(p, 'form', { accessKey: access });
  await go(p, '/account/register');
  await submit(p, 'form', registration);
  const registerCode = p.code;
  check('registration-alert-and-redirect', !!registerCode && await isPath(p, '/account/verify-phone'));
  check('resend-countdown', await evaluate(p, `!!document.querySelector('[data-otp-resend]:disabled')`));
  await shot(p, 'otp-registration-redacted');
  // Repeating the same unverified registration resumes verification during cooldown.
  if (process.env.S04_OTP_ONLY !== '1') {
    await go(p, '/account/register');
    await submit(p, 'form', registration);
    check('unverified-registration-recovery', await isPath(p, '/account/verify-phone'));
  }
  await submit(p, 'form[data-otp-form]', { Code: registerCode === '000000' ? '111111' : '000000' });
  check('registration-incorrect-code-rejected', await isPath(p, '/account/verify-phone')
    && await evaluate(p, "document.body.innerText.includes('không hợp lệ')"));
  await submit(p, 'form[data-otp-form]', { Code: registerCode });
  check('registration-verified-and-signed-in', await isPath(p, '/account'));
  await go(p, '/account/change-phone');
  p.code = null;
  await submit(p, 'form[action="/account/change-phone"]', { CurrentPassword: password, NewPhone: phone() });
  const changeCode = p.code;
  check('phone-change-alert', !!changeCode && await isPath(p, '/account/verify-new-phone'));
  await submit(p, 'form[data-otp-form]', { Code: changeCode === '000000' ? '111111' : '000000' });
  check('phone-change-incorrect-code-rejected', await isPath(p, '/account/verify-new-phone'));
  await submit(p, 'form[data-otp-form]', { Code: changeCode });
  check('phone-change-verified', await isPath(p, '/account/profile'));
  if (!await isPath(p, '/account/profile')) {
    const diagnostic = await evaluate(p, `({path:location.pathname,
      forms:[...document.querySelectorAll('form[data-otp-form]')].map(f=>({
        action:new URL(f.action).pathname,valid:f.checkValidity(),submitting:!!f.dataset.otpSubmitting,
        disabled:!!f.querySelector('button[type=submit]:disabled')
      })), invalidCode:document.body.innerText.includes('không hợp lệ'),
      expired:document.body.innerText.includes('hết hạn')})`);
    results.push({ check:'phone-change-diagnostic', result:'INFO', detail:diagnostic, navigation:p.trace });
  }
  await send('Target.disposeBrowserContext', { browserContextId: p.context });
  }

  if (process.env.S04_OTP_ONLY !== '1') {
  const guest = await newPage(5148);
  await authorize(guest);
  await go(guest, '/booking/manage/guest/S04-20270101-01');
  await submit(guest, 'form[action$="/otp/send"]', { phone: '0991000295' });
  const guestCode = guest.code;
  check('guest-alert-and-phone-persistence', !!guestCode && await evaluate(guest,
    `!!document.querySelector('form[action$="/otp/verify"] input[name=phone][type=hidden]')`));
  await submit(guest, 'form[action$="/otp/verify"]', { challengeCode: guestCode === '000000' ? '111111' : '000000' });
  check('guest-incorrect-code-rejected', await isPath(guest, '/booking/manage/guest/S04-20270101-01'));
  await submit(guest, 'form[action$="/otp/verify"]', { challengeCode: guestCode });
  check('guest-verified', await isPath(guest, '/booking/manage/guest/S04-20270101-01/reschedule'));
  await send('Target.disposeBrowserContext', { browserContextId: guest.context });

  const modal = await newPage(5148);
  await go(modal, '/');
  const message = `Sân 'A' "B" <script>window.s04Xss=true</script> & tiếng Việt`;
  await evaluate(modal, `(() => {
    const f = document.createElement('form'); f.id = 's04-test-form';
    f.dataset.confirmTrigger = ${JSON.stringify(message)};
    const input = document.createElement('input'); input.name = 'required'; input.required = true; input.value = 'ok';
    const button = document.createElement('button'); button.name = 'decision'; button.value = 'confirm'; button.textContent = 'Thử nghiệm';
    f.append(input, button);
    document.body.append(f);
    window.s04Submissions = [];
    document.addEventListener('submit', e => {
      if (e.target !== f || document.querySelector('[data-confirm-dialog]').open) return;
      window.s04Submissions.push({ value: e.submitter?.value, prevented: e.defaultPrevented });
      e.preventDefault();
    });
    f.querySelector('button').focus(); f.requestSubmit(f.querySelector('button'));
  })()`);
  check('modal-plain-text-xss-safe', await evaluate(modal,
    `document.querySelector('[data-confirm-message]').textContent === ${JSON.stringify(message)}
      && !window.s04Xss && !document.querySelector('[data-confirm-message] script')`));
  check('modal-initial-focus', await evaluate(modal, "document.activeElement.matches('[data-confirm-cancel]')"));
  await send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 }, modal.id);
  await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Escape', code: 'Escape', windowsVirtualKeyCode: 27 }, modal.id);
  await sleep(150);
  check('modal-escape-focus-restored', await evaluate(modal,
    `!document.querySelector('[data-confirm-dialog]').open && document.activeElement.matches('#s04-test-form button')`));
  await evaluate(modal, `document.querySelector('#s04-test-form button').click(); document.querySelector('[data-confirm-cancel]').click()`);
  await sleep(150);
  check('modal-cancel-no-submit', await evaluate(modal, 'window.s04Submissions.length === 0'));
  await evaluate(modal, `document.querySelector('#s04-test-form button').click(); document.querySelector('[data-confirm-accept]').click()`);
  await sleep(100);
  await evaluate(modal, `document.querySelector('#s04-test-form').requestSubmit(document.querySelector('#s04-test-form button'))`);
  check('modal-submitter-and-duplicate-guard', await evaluate(modal,
    `window.s04Submissions.length === 2 && window.s04Submissions[0].value === 'confirm'
      && !window.s04Submissions[0].prevented && window.s04Submissions[1].prevented`));
  await send('Target.disposeBrowserContext', { browserContextId: modal.context });
  }
} catch (error) {
  results.push({ check: 'interaction-run', result: 'ERROR', detail: error.message });
} finally {
  const log = process.env.S04_GUEST_MODAL_ONLY === '1' ? 'guest-modal.json'
    : process.env.S04_OTP_ONLY === '1' ? 'otp-followup.json' : 'interactions.json';
  await fs.writeFile(path.join(out, 'logs', log), JSON.stringify(results, null, 2));
  console.log(JSON.stringify(results));
  ws.close();
}
