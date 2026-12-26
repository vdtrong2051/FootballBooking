// Local, read-only Chromium checks. Requires a running test application.
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { spawn } = require('node:child_process');
const assert = require('node:assert/strict');
const base = process.env.UI_TEST_URL || 'http://127.0.0.1:5187';
if (!['localhost', '127.0.0.1', '[::1]'].includes(new URL(base).hostname))
  throw new Error('Browser checks require a local test URL.');
const chrome = process.env.CHROME_PATH || 'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe';
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'footballbooking-ui-'));
const output = path.resolve(process.env.UI_TEST_OUTPUT || 'Evidence/FIX-UI-08-10/Run-20261226-UI/Screenshots/After');
const child = spawn(chrome, ['--headless=new', '--disable-gpu', '--no-first-run',
  '--remote-debugging-port=0', '--user-data-dir=' + profile, 'about:blank'], { windowsHide: true });
let browserError = '';
child.stderr?.on('data', data => { browserError = (browserError + data).slice(-2000); });
child.on('error', error => { browserError = error.message; });
const exited = new Promise(resolve => child.once('exit', resolve));
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
let socket;
async function run() {
  let port;
  for (let i = 0; i < 100; i++) {
    const file = path.join(profile, 'DevToolsActivePort');
    if (fs.existsSync(file)) { port = fs.readFileSync(file, 'utf8').split(/\r?\n/)[0]; break; }
    if (child.exitCode !== null) break;
    await sleep(100);
  }
  if (!port) throw new Error('Chromium debugging endpoint did not start. ' + browserError);
  const target = await (await fetch('http://127.0.0.1:' + port + '/json/new?about:blank', { method: 'PUT' })).json();
  socket = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((resolve, reject) => { socket.onopen = resolve; socket.onerror = reject; });
  let id = 0;
  const pending = new Map(), errors = [];
  socket.onmessage = ({ data }) => {
    const msg = JSON.parse(data);
    if (msg.id) {
      const p = pending.get(msg.id);
      if (p) { pending.delete(msg.id); msg.error ? p.reject(msg.error) : p.resolve(msg.result); }
    } else if (msg.method === 'Fetch.requestPaused') {
      const selected = fixtureSelected;
      const slots = Array.from({ length: 33 }, (_, i) => ({
        startMinute: 360 + i * 30, endMinute: 420 + i * 30,
        isAvailable: i % 5 !== 0 || 360 + i * 30 === selected,
        unavailableReason: i % 5 === 0 ? 'Khung giờ thử nghiệm' : null
      }));
      send('Fetch.fulfillRequest', { requestId: msg.params.requestId, responseCode: 200,
        responseHeaders: [{ name: 'Content-Type', value: 'application/json' }],
        body: Buffer.from(JSON.stringify(slots)).toString('base64') }).catch(() => {});
    } else if (msg.method === 'Runtime.exceptionThrown') errors.push(msg.params.exceptionDetails.text);
    else if (msg.method === 'Log.entryAdded' && msg.params.entry.level === 'error') errors.push(msg.params.entry.text);
  };
  const send = (method, params = {}) => new Promise((resolve, reject) => {
    const n = ++id; pending.set(n, { resolve, reject }); socket.send(JSON.stringify({ id: n, method, params }));
  });
  let fixtureSelected = -1;
  const evaluate = async expression => (await send('Runtime.evaluate', { expression, returnByValue: true })).result.value;
  const waitFor = async expression => {
    for (let i = 0; i < 150; i++) {
      if (await evaluate(expression)) return;
      await sleep(200);
    }
    const diagnostic = await evaluate("({path: location.pathname, calendar: !!document.querySelector('#admin-schedule-calendar'), scripts: [...document.scripts].map(s => s.getAttribute('src')).filter(Boolean)})");
    throw new Error('Timed out waiting for browser state. ' + JSON.stringify({ diagnostic, errors }));
  };
  const screenshot = async name => {
    fs.mkdirSync(output, { recursive: true });
    const { cssContentSize } = await send('Page.getLayoutMetrics');
    const shot = await send('Page.captureScreenshot', {
      format: 'png', captureBeyondViewport: true,
      clip: { x: 0, y: 0, width: cssContentSize.width, height: cssContentSize.height, scale: 1 }
    });
    fs.writeFileSync(path.join(output, name + '.png'), Buffer.from(shot.data, 'base64'));
  };
  const screenshotElement = async (name, selector) => {
    const rect = await evaluate(`(() => { const r = document.querySelector(${JSON.stringify(selector)}).getBoundingClientRect();
      return { x: r.left + scrollX, y: r.top + scrollY, width: r.width, height: r.height, scale: 1 }; })()`);
    const shot = await send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true, clip: rect });
    fs.writeFileSync(path.join(output, name + '.png'), Buffer.from(shot.data, 'base64'));
  };
  await send('Page.enable'); await send('Runtime.enable'); await send('Log.enable'); await send('Network.enable');
  await send('Emulation.setLocaleOverride', { locale: 'en-US' });
  await send('Emulation.setTimezoneOverride', { timezoneId: 'America/New_York' });
  if (process.env.UI_TEST_CALENDAR_ONLY !== '1') {
  for (const width of [360, 375, 390, 768, 1024, 1440]) {
    await send('Emulation.setDeviceMetricsOverride', { width, height: width < 768 ? 844 : 900, deviceScaleFactor: 1, mobile: false });
    await send('Page.navigate', { url: base + '/booking?uiWidth=' + width });
    let ready = false;
    for (let i = 0; i < 150; i++) {
      if (await evaluate("location.search === '?uiWidth=" + width + "' && document.readyState === 'complete' && !!document.querySelector('#gd1-booking-form')")) { ready = true; break; }
      await sleep(200);
    }
    assert.ok(ready, 'Booking form unavailable at ' + width + 'px');
    const state = await evaluate(`({
      overflow: document.documentElement.scrollWidth > innerWidth,
      slotsScroll: getComputedStyle(document.querySelector('#gd1-slots')).overflowY,
      summaryBeforeSubmit: !!(document.querySelector('.fb4b-quote-aside').compareDocumentPosition(document.querySelector('#gd1-submit')) & Node.DOCUMENT_POSITION_FOLLOWING),
      steps: document.querySelectorAll('.fb4b-stepper a').length,
      duplicateIds: (() => { const ids = [...document.querySelectorAll('[id]')].map(e => e.id); return ids.filter((x,i) => ids.indexOf(x) !== i); })()
    })`);
    assert.equal(state.overflow, false);
    assert.notEqual(state.slotsScroll, 'auto');
    assert.equal(state.summaryBeforeSubmit, true);
    assert.equal(state.steps, 3);
    assert.deepEqual(state.duplicateIds, []);
    await evaluate("document.querySelector('#CustomerName').value = 'Nguyễn Minh Tuấn'");
    const layout = await evaluate(`(() => {
      const summary = document.querySelector('.fb4b-quote-aside').getBoundingClientRect();
      const submit = document.querySelector('#gd1-submit').getBoundingClientRect();
      const fields = document.querySelector('.fb4b-booking-fields').getBoundingClientRect();
      return { before: summary.bottom <= submit.top, right: summary.left >= fields.right - 1 };
    })()`);
    if (width < 768) assert.ok(layout.before, 'Summary and deposit appear before submit');
    if (width >= 1024) assert.ok(layout.right, 'Desktop quote stays beside the form');
    if ([390, 1440].includes(width)) {
      await waitFor("!!document.querySelector('#gd1-slots input:not(:disabled)')");
      await evaluate("document.querySelector('#gd1-slots input:not(:disabled)').click()");
      await waitFor("!document.querySelector('#gd1-submit').disabled");
      await evaluate("document.activeElement?.blur(); window.scrollTo(0, 0)");
      await sleep(200);
      await screenshot('booking-' + width);
    }
    if (width === 390) {
      await evaluate("document.querySelector('.fb4b-stepper a:nth-child(2)').focus()");
      await send('Input.dispatchKeyEvent', { type: 'keyDown', key: 'Enter', code: 'Enter', windowsVirtualKeyCode: 13 });
      await send('Input.dispatchKeyEvent', { type: 'keyUp', key: 'Enter', code: 'Enter', windowsVirtualKeyCode: 13 });
    } else {
      await evaluate("document.querySelector('.fb4b-stepper a:nth-child(2)').click()");
    }
    assert.equal(await evaluate("document.activeElement.id"), 'booking-step-2');
    assert.equal(await evaluate("document.querySelector('.fb4b-stepper [aria-current=step]').getAttribute('href')"), '#booking-step-2');
    await evaluate("document.querySelector('.fb4b-stepper a:nth-child(3)').click()");
    assert.equal(await evaluate("document.activeElement.id"), 'booking-step-3');
    await evaluate("document.querySelector('.fb4b-stepper a:first-child').click()");
    assert.equal(await evaluate("document.activeElement.id"), 'booking-step-1');
    assert.equal(await evaluate("document.querySelector('#CustomerName').value"), 'Nguyễn Minh Tuấn', 'Step navigation retains input');
    await evaluate("document.querySelector('#CustomerName').value = ''");
    const required = await evaluate(`['FieldId','BookingDateText','DurationMinutes','CustomerName','CustomerPhone'].map(id => {
      const input = document.getElementById(id);
      return !!input && !!document.querySelector('label[for="' + id + '"]')?.textContent.includes('*');
    })`);
    assert.ok(required.every(Boolean), 'Required fields have visible markers');
    const methods = await evaluate("[...document.querySelectorAll('.fb4b-payment-choice')].map(e => e.textContent.trim())");
    assert.ok(['MoMo','ZaloPay','Thẻ ngân hàng','Tiền mặt'].every(m => methods.some(t => t.includes(m))), 'Vietnamese payment methods');
    assert.ok(!methods.some(t => t.includes('VietQR') || t.includes('Chuyển khoản')), 'Development hides real bank methods');
    await waitFor("document.querySelectorAll('#gd1-slots input:not(:disabled)').length > 0");
    const available = await evaluate("document.querySelectorAll('#gd1-slots input:not(:disabled)').length");
    assert.ok(available > 0, 'Availability required for quote checks');
    await evaluate("document.querySelector('#gd1-slots input:not(:disabled)').click()");
    let quoted = false;
    for (let i = 0; i < 100; i++) {
      if (await evaluate("!document.querySelector('#gd1-submit').disabled")) { quoted = true; break; }
      await sleep(150);
    }
    assert.ok(quoted, 'Quote must complete before submission is enabled');
    assert.ok(await evaluate("document.querySelector('#gd1-price-total').textContent.includes('₫') && document.querySelector('#gd1-price-deposit').textContent.includes('₫')"));
    if (width === 390) {
      assert.ok(await evaluate("(() => { const f = jQuery('#gd1-booking-form'); const valid = f.valid(); f.validate().resetForm(); return !valid && !!document.querySelector('#CustomerName[data-val-required]') && !!document.querySelector('#CustomerPhone[data-val-required]'); })()"), 'Client validation matches required metadata');
      fixtureSelected = Number(await evaluate("document.querySelector('#gd1-slots input:checked').value"));
      await send('Fetch.enable', { patterns: [{ urlPattern: '*availability*', requestStage: 'Request' }] });
      await evaluate("window.dispatchEvent(new Event('focus'))");
      await waitFor("!!document.querySelector('#gd1-slots input[aria-label*=\"Khung giờ thử nghiệm\"]')");
      const fixture = await evaluate(`({ count: document.querySelectorAll('#gd1-slots input').length,
        selected: Number(document.querySelector('#gd1-slots input:checked')?.value),
        lastReachable: (() => { const e = document.querySelector('#gd1-slots label:last-child'); e.scrollIntoView(); const r = e.getBoundingClientRect(); return r.top < innerHeight && r.bottom > 0; })(),
        scroll: getComputedStyle(document.querySelector('#gd1-slots')).overflowY })`);
      assert.equal(fixture.count, 33);
      assert.equal(fixture.selected, fixtureSelected);
      assert.ok(fixture.lastReachable && fixture.scroll !== 'auto');
      await send('Fetch.disable');
      console.log('Booking 33-slot browser fixture PASS');
    }
    if (width === 390) {
      await screenshotElement('step-navigation', '.fb4b-stepper');
      await screenshotElement('booking-slots', '#gd1-slots');
      await screenshotElement('booking-summary', '.fb4b-quote-aside');
      const original = await evaluate("document.querySelector('#gd1-price-total').textContent.trim()");
      await evaluate(`(() => { const q = document.querySelector('input[name^="Services["][name$=".Quantity"]');
        q.value = '1'; q.dispatchEvent(new Event('input', { bubbles:true })); })()`);
      await waitFor("!document.querySelector('#gd1-submit').disabled");
      assert.notEqual(await evaluate("document.querySelector('#gd1-price-total').textContent.trim()"), original, 'Service updates quote');
      const chooseAvailable = async () => {
        await waitFor("!!document.querySelector('#gd1-slots input:not(:disabled)')");
        await evaluate("document.querySelector('#gd1-slots input:not(:disabled)').click()");
        await waitFor("!document.querySelector('#gd1-submit').disabled");
      };
      await evaluate(`(() => { const e = document.querySelector('#FieldId'); e.selectedIndex = 1;
        e.dispatchEvent(new Event('change', { bubbles:true })); })()`);
      await chooseAvailable();
      assert.ok(await evaluate("document.querySelector('#gd1-summary-field').textContent.includes(document.querySelector('#FieldId').selectedOptions[0].textContent.trim())"));
      await evaluate(`(() => { const e = document.querySelector('#DurationMinutes'); e.value = '90';
        e.dispatchEvent(new Event('change', { bubbles:true })); })()`);
      await chooseAvailable();
      await evaluate(`(() => { const e = document.querySelector('#BookingDateText'); const [d,m,y] = e.value.split('/').map(Number);
        const next = new Date(Date.UTC(y,m-1,d+1)); e.value = String(next.getUTCDate()).padStart(2,'0') + '/' +
          String(next.getUTCMonth()+1).padStart(2,'0') + '/' + next.getUTCFullYear();
        e.dispatchEvent(new Event('input', { bubbles:true })); })()`);
      await waitFor("!document.querySelector('#gd1-slots input:checked')");
      await chooseAvailable();
      await evaluate(`(() => { const p = document.querySelector('#CustomerPhone'); p.value = '0901234567';
        const e = document.querySelector('#PromotionCode'); e.value = 'ANPHU50';
        e.dispatchEvent(new Event('input', { bubbles:true })); })()`);
      await waitFor("!document.querySelector('#gd1-submit').disabled");
      assert.equal(await evaluate("document.querySelector('#gd1-price-discount').textContent.trim()"), '-50.000 ₫', 'Promotion updates quote');
      await evaluate(`(() => { const e = document.querySelector('#PromotionCode'); e.value = 'NOT-VALID';
        e.dispatchEvent(new Event('input', { bubbles:true })); })()`);
      await waitFor("document.querySelector('#gd1-submit').disabled && document.querySelector('#gd1-quote-errors').textContent.includes('khuyến mãi')");
      console.log('Booking field, duration, date, service and promotion quotes PASS');
      const guarded = await evaluate(`(() => {
        const date = document.querySelector('#BookingDateText');
        date.value = 'không hợp lệ';
        date.dispatchEvent(new Event('input', { bubbles:true }));
        const event = new Event('submit', { bubbles:true, cancelable:true });
        document.querySelector('#gd1-booking-form').dispatchEvent(event);
        return document.querySelector('#gd1-submit').disabled && event.defaultPrevented &&
          document.querySelector('#gd1-price-total').textContent.trim() === '0 ₫' &&
          document.querySelector('#gd1-price-deposit').textContent.trim() === '0 ₫';
      })()`);
      assert.ok(guarded, 'Invalid date clears quote and prevents submission');
      console.log('Booking invalid quote and submit guard PASS');
    }
    console.log('Booking', width, 'PASS');
  }
  if (process.env.UI_TEST_PUBLIC_ONLY === '1') {
    assert.deepEqual(errors, [], 'Browser console errors');
    console.log('Public browser checks PASS; admin checks NOT_RUN');
    return;
  }
  for (const [route, marker] of [['/fields', 'Sân bóng'], ['/promotions', 'Ưu đãi cho mỗi cuộc hẹn']]) {
    await send('Page.navigate', { url: base + route });
    await waitFor("document.readyState === 'complete' && document.body.innerText.includes(" + JSON.stringify(marker) + ")");
    if (route === '/promotions') {
      const badges = await evaluate("[...document.querySelectorAll('article')].map(e => e.firstElementChild.textContent.trim())");
      assert.ok(badges.length > 0, 'Promotion fixtures required');
      assert.ok(badges.every(t => t.includes('₫') || t.includes('%')), 'Promotion units');
      await screenshot('promotions');
    }
    if (route === '/fields') {
      const field = await evaluate("document.querySelector('a[href^=\"/fields/\"]')?.getAttribute('href')");
      assert.ok(field, 'Field detail link');
      await send('Page.navigate', { url: base + field });
      await waitFor("location.pathname === " + JSON.stringify(field) + " && document.readyState === 'complete'");
      assert.ok(await evaluate("document.body.innerText.includes('₫')"), 'Field price currency');
      await screenshot('field-detail');
    }
    console.log(route, 'PASS');
  }
  }
  if (process.env.UI_TEST_COOKIES) await send('Network.setCookies', { cookies: JSON.parse(process.env.UI_TEST_COOKIES) });
  await send('Page.navigate', { url: base + '/admin/schedule' });
  await waitFor("!!document.querySelector('#admin-schedule-calendar.fc, #admin-schedule-calendar .fc')");
  const today = await evaluate(`(() => {
    const parts = Object.fromEntries(new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh',
      year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(new Date()).map(p => [p.type,p.value]));
    return parts.year + '-' + parts.month + '-' + parts.day;
  })()`);
  assert.equal(await evaluate("document.querySelector('#date').value"), today, 'Business date in browser');
  const displayedDate = await evaluate("document.querySelector('#schedule-date-display')?.value");
  assert.equal(displayedDate, today.split('-').reverse().join('/'), 'Business date uses Vietnamese display in en-US');
  const dateValidation = await evaluate(`(() => {
    const display = document.querySelector('#schedule-date-display');
    display.value = '31/02/2026'; display.dispatchEvent(new Event('input', {bubbles:true}));
    const invalid = !display.checkValidity() && document.querySelector('#date').value === '';
    display.value = '27/07/2026'; display.dispatchEvent(new Event('input', {bubbles:true}));
    return invalid && display.checkValidity() && document.querySelector('#date').value === '2026-07-27';
  })()`);
  assert.ok(dateValidation, 'Date filter validates and retains ISO form value');
  await evaluate("document.querySelector('#date').form.requestSubmit()");
  await waitFor("location.search.includes('date=2026-07-27')");
  console.log('Calendar business date PASS');
  await send('Page.navigate', { url: base + '/admin/schedule?date=2026-07-26' });
  let calendarReady = false;
  for (let i = 0; i < 150; i++) {
    if (await evaluate("!!document.querySelector('#admin-schedule-calendar.fc, #admin-schedule-calendar .fc')")) { calendarReady = true; break; }
    await sleep(200);
  }
  assert.ok(calendarReady, 'Admin calendar unavailable. Provide an authorized local test session.');
  for (const [view, button] of [['Month','dayGridMonth'], ['Week','timeGridWeek'], ['Day','timeGridDay']]) {
    await evaluate("document.querySelector('.fc-" + button + "-button').click()");
    await sleep(500);
    const colors = await evaluate("[...document.querySelectorAll('.fc-event:not(.fc-bg-event)')].map(e => getComputedStyle(e).backgroundColor)");
    assert.ok(colors.length > 0, view + ' requires seeded bookings.');
    assert.ok(new Set(colors).size > 1, view + ' requires multiple status colors.');
    const matches = await evaluate(`[...document.querySelectorAll('.fc-event:not(.fc-bg-event)')].map(e => {
      const tone = [...e.classList].find(c => c.startsWith('fb-calendar-event-'));
      const legend = tone && document.querySelector('.fb4c-schedule-legend .' + tone);
      return !!legend && getComputedStyle(e).backgroundColor === getComputedStyle(legend).backgroundColor;
    })`);
    assert.ok(matches.every(Boolean), view + ' event colors must match legend');
    assert.ok(await evaluate("!!document.querySelector('.fb-schedule-event-name')?.textContent.trim()"), view + ' customer name');
    if (view !== 'Month') {
      assert.ok(await evaluate("[...document.querySelectorAll('.fb-schedule-event-name')].some(e => e.textContent === 'Trịnh Minh Quân' && e.getBoundingClientRect().height > 0)"), view + ' 60-minute customer name');
      assert.ok(await evaluate("(() => { const e = document.querySelector('.fc-bg-event'); const l = document.querySelector('.fb4c-schedule-legend .fb-calendar-event-neutral'); return !!e && !!l && getComputedStyle(e).backgroundColor === getComputedStyle(l).backgroundColor; })()"), view + ' field block color');
      assert.ok(await evaluate("Number(getComputedStyle(document.querySelector('.fc-bg-event')).opacity) === 1"), view + ' field block color is fully visible');
    }
    await screenshot('calendar-' + view);
    console.log('Calendar', view, 'PASS');
  }
  for (const [status, tone] of [['Cancelled', 'danger'], ['Expired', 'neutral']]) {
    await send('Page.navigate', { url: base + '/admin/schedule?date=2026-07-26&status=' + status });
    await waitFor("!!document.querySelector('.fc-event:not(.fc-bg-event)')");
    assert.ok(await evaluate("!!document.querySelector('.fc-event.fb-calendar-event-" + tone + "')"));
    assert.ok(await evaluate("getComputedStyle(document.querySelector('.fc-event.fb-calendar-event-" + tone + "')).backgroundColor === getComputedStyle(document.querySelector('.fb4c-schedule-legend .fb-calendar-event-" + tone + "')).backgroundColor"));
    assert.equal(await evaluate("document.querySelector('#status').value"), status);
    await screenshot('calendar-' + status);
    console.log('Calendar filter', status, 'PASS');
  }
  await send('Page.navigate', { url: base + '/admin/schedule?date=2026-07-26' });
  await waitFor("!!document.querySelector('.fc-timegrid-slot-lane')");
  const point = await evaluate(`(() => {
    const lane = document.querySelector('.fc-timegrid-slot-lane'); lane.scrollIntoView({block:'center'});
    const r = lane.getBoundingClientRect(); return {x:r.left + r.width/2, y:r.top + r.height/2};
  })()`);
  await send('Input.dispatchMouseEvent', { type: 'mousePressed', ...point, button: 'left', clickCount: 1 });
  await send('Input.dispatchMouseEvent', { type: 'mouseReleased', ...point, button: 'left', clickCount: 1 });
  await waitFor("location.pathname.startsWith('/admin/bookings/create')");
  console.log('Calendar date navigation PASS');
  await send('Page.navigate', { url: base + '/admin/schedule?date=2026-07-26' });
  await waitFor("!!document.querySelector('.fc-event:not(.fc-bg-event)')");
  await evaluate("document.querySelector('.fc-event:not(.fc-bg-event)').click()");
  await waitFor("location.pathname.startsWith('/admin/bookings/')");
  await waitFor("document.readyState === 'complete' && document.body.innerText.includes('₫')");
  await screenshot('booking-detail');
  console.log('Calendar event navigation PASS');
  await send('Page.navigate', { url: base + '/admin/payments' });
  await waitFor("document.readyState === 'complete' && document.body.innerText.includes('Thanh toán')");
  assert.ok(await evaluate("document.body.innerText.includes('VietQR') && document.body.innerText.includes('MoMo') && document.body.innerText.includes('Cần đối soát') && document.body.innerText.includes('Chờ thanh toán')"));
  await screenshot('admin-payments');
  console.log('Admin payments PASS');
  await send('Page.navigate', { url: base + '/account/payments' });
  await waitFor("location.pathname === '/account/payments' && document.readyState === 'complete'");
  assert.ok(await evaluate("document.body.innerText.includes('Đã ghi nhận') && document.body.innerText.includes('Tiền mặt') && document.body.innerText.includes('₫')"), 'Account payment history labels');
  await screenshot('account-payments');
  console.log('Account payment history PASS');
  await send('Page.navigate', { url: base + '/admin/promotions' });
  await waitFor("location.pathname === '/admin/promotions' && !!document.querySelector('a[href*=\"/edit\"]')");
  const edit = await evaluate("document.querySelector('a[href*=\"/edit\"]').getAttribute('href')");
  await send('Page.navigate', { url: base + edit });
  await waitFor("!!document.querySelector('input[name=StartsAtText]') && location.pathname === " + JSON.stringify(edit));
  assert.ok(await evaluate("/^\\d{4}-\\d{2}-\\d{2}T\\d{2}:\\d{2}$/.test(document.querySelector('input[name=StartsAtText]').value) && /^\\d{4}-\\d{2}-\\d{2}T\\d{2}:\\d{2}$/.test(document.querySelector('input[name=EndsAtText]').value)"));
  console.log('Promotion edit local time PASS');
  assert.deepEqual(errors, [], 'Browser console errors');
}
run().catch(error => { console.error(error); process.exitCode = 1; }).finally(async () => {
  socket?.close(); child.kill();
  if (child.exitCode === null && child.pid) await Promise.race([exited, sleep(3000)]);
  const resolved = path.resolve(profile);
  if (path.dirname(resolved) === path.resolve(os.tmpdir()) && path.basename(resolved).startsWith('footballbooking-ui-'))
    fs.rmSync(resolved, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
});
