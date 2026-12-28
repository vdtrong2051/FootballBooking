import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';

const root = path.resolve(import.meta.dirname, '../..');
const source = file => fs.readFileSync(path.join(root, 'src/FootballBooking.Web/wwwroot/js', file), 'utf8');
const tick = () => new Promise(resolve => setImmediate(resolve));
function deferredFetch() {
  const calls = [];
  return { calls, fetch: (url, options) => new Promise(resolve => calls.push({ url, options, resolve })),
    reply(index, value) { calls[index].resolve({ ok: true, json: async () => value }); } };
}
function element(value = '') {
  const events = {};
  return { value, textContent: '', disabled: false, events, options: [], selectedIndex: 0,
    addEventListener(name, fn) { events[name] = fn; }, setAttribute() {}, removeAttribute() {},
    replaceChildren() {}, append() {}, querySelector() { return null; }, querySelectorAll() { return []; } };
}
function publicForm() {
  const ids = ['gd1-booking-form','FieldId','BookingDateText','DurationMinutes','gd1-slots','gd1-slot-status',
    'gd1-quote-status','gd1-quote-errors','gd1-submit','CustomerPhone','PromotionCode','gd1-price-court',
    'gd1-price-services','gd1-price-discount','gd1-price-total','gd1-price-deposit','gd1-price-segments',
    'gd1-summary-field','gd1-summary-date','gd1-summary-time'];
  const elements = Object.fromEntries(ids.map(id => [id, element()]));
  elements.FieldId.value = 'field'; elements.FieldId.options = [{ textContent: 'Sân' }];
  elements.BookingDateText.value = '17/11/2026'; elements.DurationMinutes.value = '60';
  elements['gd1-submit'].disabled = true;
  const radios = ['1080','1200'].map(value => ({ ...element(value), disabled: false, closest: () => element() }));
  radios[0].checked = true;
  const slots = elements['gd1-slots'];
  slots.querySelector = () => radios.find(r => r.checked && !r.disabled) || null;
  slots.querySelectorAll = () => radios;
  const network = deferredFetch(), timers = {};
  const document = { hidden: false, activeElement: null, getElementById: id => elements[id],
    querySelectorAll: () => [], querySelector: () => null, addEventListener() {}, createElement: () => element() };
  const window = { addEventListener() {}, setInterval: fn => { timers.poll = fn; } };
  vm.runInNewContext(source('booking-gd1.js'), { document, window, fetch: network.fetch, AbortController,
    VietnameseDisplay: { money: String, discount: String, minute: String }, setTimeout, clearTimeout, Node: {} });
  const select = index => {
    radios.forEach((r, i) => { r.checked = i === index; });
    slots.events.change({ target: { matches: () => true } });
  };
  return { elements, radios, network, timers, select };
}
const quote = totalAmount => ({ isValid: true, totalAmount, courtAmount: totalAmount, servicesAmount: 0,
  serviceAmount: 0, discountAmount: 0, depositRequiredAmount: 0, segments: [], errors: [] });

test('a quiet availability poll does not invalidate an in-flight quote', async () => {
  const { elements, network, timers, select } = publicForm();
  select(0); timers.poll();
  network.reply(1, [{ startMinute: 1080, isAvailable: true }, { startMinute: 1200, isAvailable: true }]);
  await tick(); network.reply(0, quote(200000)); await tick();
  assert.equal(elements['gd1-submit'].disabled, false);
  assert.equal(elements['gd1-price-total'].textContent, '200000');
});

test('a stale quote cannot replace the latest selected slot quote', async () => {
  const { elements, network, select } = publicForm();
  select(0); select(1);
  network.reply(1, quote(300000)); await tick();
  network.reply(0, quote(100000)); await tick();
  assert.equal(elements['gd1-price-total'].textContent, '300000');
  assert.equal(elements['gd1-submit'].disabled, false);
});

test('a poll invalidates the quote when the currently selected slot becomes unavailable', async () => {
  const { elements, network, timers, select } = publicForm();
  select(0); network.reply(0, quote(200000)); await tick();
  timers.poll(); network.reply(1, [{ startMinute: 1080, isAvailable: false }]); await tick();
  assert.equal(elements['gd1-submit'].disabled, true);
  assert.equal(elements['gd1-price-total'].textContent, '0');
});
