const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const display = require('../src/FootballBooking.Web/wwwroot/js/display-format.js');
const script = fs.readFileSync('src/FootballBooking.Web/wwwroot/js/booking-gd1.js', 'utf8');

class Element {
  constructor() { this.children = []; this.handlers = {}; this.attributes = {}; this.value = ''; }
  addEventListener(name, handler) { (this.handlers[name] ||= []).push(handler); }
  emit(name, target = this) { for (const handler of this.handlers[name] || []) handler({ target, preventDefault() {} }); }
  setAttribute(name, value) { this.attributes[name] = value; }
  removeAttribute(name) { delete this.attributes[name]; }
  append(...children) { this.children.push(...children); }
  replaceChildren(...children) { this.children = children; }
  querySelector(selector) {
    if (selector.includes('__RequestVerificationToken')) return { value: 'test-token' };
    return this.children.flatMap(x => x.children || []).find(x => x.checked && !x.disabled) || null;
  }
  querySelectorAll(selector) {
    if (selector.includes('Services[')) return [];
    return this.children.flatMap(x => x.children || []);
  }
  matches(selector) { return selector.includes('StartMinute') && this.type === 'radio'; }
  focus() { this.focused = true; }
  scrollIntoView() { this.scrolled = true; }
}

function setup(quoteFetch) {
  const ids = Object.fromEntries(['gd1-booking-form','FieldId','BookingDateText','DurationMinutes','gd1-slots',
    'gd1-slot-status','gd1-quote-status','gd1-quote-errors','gd1-submit','CustomerPhone','PromotionCode',
    'gd1-price-court','gd1-price-services','gd1-price-discount','gd1-price-total','gd1-price-deposit',
    'gd1-price-segments','gd1-summary-field','gd1-summary-date','gd1-summary-time'].map(id => [id, new Element()]));
  ids.FieldId.value = 'field'; ids.FieldId.options = [{ textContent: 'Sân 5A' }]; ids.FieldId.selectedIndex = 0;
  ids.BookingDateText.value = '26/12/2026'; ids.DurationMinutes.value = '60';
  ids['gd1-booking-form'].elements = { namedItem() {} };
  const links = Array.from({ length: 3 }, (_, i) => {
    const link = new Element(); link.attributes.href = '#booking-step-' + (i + 1); return link;
  });
  links.forEach(link => { link.getAttribute = name => link.attributes[name]; });
  const headings = links.map(() => new Element());
  const win = new Element(); win.setInterval = () => {};
  const doc = new Element();
  doc.getElementById = id => ids[id];
  doc.createElement = () => new Element();
  doc.querySelectorAll = () => links;
  doc.querySelector = selector => headings[Number(selector.slice(-1)) - 1];
  let valid = true;
  const slots = Array.from({ length: 33 }, (_, i) => ({ startMinute: 360 + i * 30, endMinute: 420 + i * 30, isAvailable: i !== 2 }));
  const fetch = async (url, options) => {
    if (!String(url).includes('/availability') && quoteFetch) return quoteFetch(url, options);
    return { ok: true, json: async () => String(url).includes('/availability') ? slots :
      { isValid: valid, courtAmount: 200000, serviceAmount: 0, discountAmount: 0, totalAmount: 200000, depositRequiredAmount: 50000 } };
  };
  vm.runInNewContext(script, { document: doc, window: win, globalThis: { VietnameseDisplay: display },
    AbortController, fetch, setTimeout, clearTimeout, Node: { DOCUMENT_POSITION_FOLLOWING: 4 } });
  return { ids, links, headings, win, setValid: value => { valid = value; } };
}
const flush = () => new Promise(resolve => setImmediate(resolve));

test('availability renders all 33 slots and preserves a still-available selection', async () => {
  const { ids, win } = setup();
  win.emit('focus'); await flush();
  const slots = ids['gd1-slots'];
  assert.equal(slots.children.length, 33);
  slots.children[4].children[0].checked = true;
  slots.emit('change', slots.children[4].children[0]); await flush();
  win.emit('focus'); await flush();
  assert.equal(slots.querySelector('input:checked').value, '480');
  assert.equal(ids['gd1-price-deposit'].textContent, '50.000 ₫');
});

test('invalid quotes clear amounts and step links focus without submitting', async () => {
  const { ids, links, headings, win, setValid } = setup();
  links[1].emit('click');
  assert.ok(headings[1].focused && headings[1].scrolled);
  assert.equal(links[1].attributes['aria-current'], 'step');
  win.emit('focus'); await flush();
  const slots = ids['gd1-slots'];
  slots.children[0].children[0].checked = true;
  setValid(false); slots.emit('change', slots.children[0].children[0]); await flush();
  assert.equal(ids['gd1-price-total'].textContent, '0 ₫');
  assert.equal(ids['gd1-price-discount'].textContent, '0 ₫');
  assert.equal(ids['gd1-submit'].disabled, true);
});

test('an older quote cannot replace a newer quote after cancellation', async () => {
  const pending = [];
  const { ids, win } = setup((url, options) => new Promise(resolve => pending.push({ resolve, signal: options.signal })));
  win.emit('focus'); await flush();
  const slots = ids['gd1-slots'];
  slots.children[0].children[0].checked = true;
  slots.emit('change', slots.children[0].children[0]);
  slots.children[0].children[0].checked = false;
  slots.children[1].children[0].checked = true;
  slots.emit('change', slots.children[1].children[0]);
  assert.equal(pending.length, 2);
  assert.equal(pending[0].signal.aborted, true);
  const response = amount => ({ ok: true, json: async () => ({ isValid: true, courtAmount: amount,
    serviceAmount: 0, discountAmount: 0, totalAmount: amount, depositRequiredAmount: 50000 }) });
  pending[1].resolve(response(300000)); await flush();
  pending[0].resolve(response(100000)); await flush();
  assert.equal(ids['gd1-price-total'].textContent, '300.000 ₫');
  assert.equal(ids['gd1-submit'].disabled, false);
});

test('repeated submission waits for a single final quote verification', async () => {
  let calls = 0, release, submissions = 0;
  const response = { ok: true, json: async () => ({ isValid: true, courtAmount: 200000,
    serviceAmount: 0, discountAmount: 0, totalAmount: 200000, depositRequiredAmount: 50000 }) };
  const { ids, win } = setup(() => ++calls === 1 ? Promise.resolve(response) : new Promise(resolve => { release = resolve; }));
  win.emit('focus'); await flush();
  const slots = ids['gd1-slots'];
  slots.children[0].children[0].checked = true;
  slots.emit('change', slots.children[0].children[0]); await flush();
  const form = ids['gd1-booking-form'];
  form.reportValidity = () => true;
  form.requestSubmit = () => { submissions++; };
  form.emit('submit'); form.emit('submit');
  assert.equal(calls, 2);
  assert.equal(submissions, 0);
  release(response); await flush();
  assert.equal(submissions, 1);
});
