import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import vm from 'node:vm';

const read = file => fs.readFileSync('src/FootballBooking.Web/' + file, 'utf8');

function eventTarget() {
  const handlers = new Map();
  return {
    addEventListener(type, handler) {
      if (!handlers.has(type)) handlers.set(type, []);
      handlers.get(type).push(handler);
    },
    emit(type, event = {}) { for (const handler of handlers.get(type) || []) handler(event); }
  };
}

test('confirmation preserves the submitter and prevents a second submission', () => {
  const document = eventTarget();
  const cancel = Object.assign(eventTarget(), { focus() { document.activeElement = cancel; } });
  const accept = eventTarget();
  const message = {};
  const dialog = Object.assign(eventTarget(), {
    open: false,
    showModal() { this.open = true; },
    close() { this.open = false; this.emit('close'); },
    querySelector(selector) {
      return ({ '[data-confirm-cancel]': cancel, '[data-confirm-accept]': accept,
        '[data-confirm-message]': message })[selector];
    }
  });
  document.getElementById = () => null;
  document.querySelector = selector => selector === '[data-confirm-dialog]' ? dialog : null;
  document.querySelectorAll = () => [];
  const window = Object.assign(eventTarget(), { matchMedia: () => eventTarget() });
  class Form {
    constructor() { this.sent = []; this.valid = true; }
    matches() { return false; }
    requestSubmit(submitter) {
      if (!this.valid) return;
      const event = { target: this, submitter, prevented: false, preventDefault() { this.prevented = true; } };
      document.emit('submit', event);
      if (!event.prevented) this.sent.push(submitter);
    }
  }
  const source = read('Scripts/site.js').replace(/^import .*;\s*$/gm, '');
  vm.runInNewContext(source, { document, window, HTMLFormElement: Form, initializeAccountCenter() {}, initializeLocalDates() {} });
  document.emit('DOMContentLoaded');
  const form = new Form();
  const trigger = { dataset: { confirmTrigger: '<b>Hủy lịch</b>' } };
  const submitter = { value: 'cancel', closest: () => trigger, focus() { document.activeElement = submitter; } };
  submitter.focus();
  form.requestSubmit(submitter);
  assert.equal(dialog.open, true);
  assert.equal(message.textContent, '<b>Hủy lịch</b>');
  assert.equal(document.activeElement, cancel);
  cancel.emit('click');
  assert.equal(document.activeElement, submitter);
  assert.equal(form.sent.length, 0);
  form.requestSubmit(submitter);
  accept.emit('click');
  assert.deepEqual(form.sent, [submitter]);
  form.requestSubmit(submitter);
  assert.equal(form.sent.length, 1);
});

test('an empty zone clears the field and announces the empty state', () => {
  const view = read('Views/Booking/Create.cshtml');
  const source = view.match(/<script>([\s\S]*?)<\/script>/)?.[1];
  assert.ok(source);
  const document = eventTarget();
  const zone = Object.assign(eventTarget(), { value: '' });
  const field = { options: [{ dataset: { zone: 'a' } }, { dataset: { zone: 'b' } }], selectedIndex: 0,
    changes: 0, dispatchEvent() { this.changes++; } };
  const notice = { hidden: true };
  document.getElementById = id => ({ 'gd5c-zone': zone, FieldId: field, 'booking-zone-empty': notice })[id];
  vm.runInNewContext(source, { document, Event: class Event {} });
  document.emit('DOMContentLoaded');
  zone.value = 'missing'; zone.emit('change');
  assert.equal(field.selectedIndex, -1);
  assert.equal(notice.hidden, false);
  assert.ok(field.options.every(option => option.hidden));
  zone.value = 'b'; zone.emit('change');
  assert.equal(field.selectedIndex, 1);
  assert.equal(notice.hidden, true);
  assert.equal(field.changes, 2);
});

test('calendar reacts only to width changes and disconnects on pagehide', () => {
  const calendarElement = { dataset: {} };
  const document = { getElementById: id => id === 'admin-schedule-calendar' ? calendarElement : null,
    createElement: () => ({ children: [], append(...nodes) { this.children.push(...nodes); }, setAttribute() {} }) };
  const window = Object.assign(eventTarget(), { matchMedia: () => ({ matches: false }) });
  let calendar, observer, updates = 0;
  class Calendar {
    constructor(element, options) { this.options = options; calendar = this; }
    render() {}
    updateSize() { updates++; }
  }
  class ResizeObserver {
    constructor(callback) { this.callback = callback; observer = this; }
    observe(element) { this.element = element; }
    disconnect() { this.disconnected = true; }
  }
  const source = read('Scripts/admin-schedule.js').replace(/^import .*;\s*$/gm, '');
  vm.runInNewContext(source, { document, window, Calendar, ResizeObserver, dayGridPlugin: {},
    timeGridPlugin: {}, interactionPlugin: {}, viLocale: {},
    requestAnimationFrame: callback => { callback(); return 1; }, cancelAnimationFrame() {} });
  assert.equal(observer.element, calendarElement);
  observer.callback([{ contentRect: { width: 800 } }]);
  observer.callback([{ contentRect: { width: 800 } }]);
  observer.callback([{ contentRect: { width: 620 } }]);
  assert.equal(updates, 2);
  const content = calendar.options.eventContent({ timeText: '18:00 - 19:00', event: {
    title: 'Sân 5A · <b>Khách</b>', start: new Date(0), end: new Date(3600000),
    extendedProps: { fieldName: 'Sân 5A', status: 'Đã xác nhận' }
  } });
  const body = content.domNodes[0];
  assert.match(body.className, /fb-schedule-event-short/);
  assert.equal(body.children[0].children[1].textContent, '<b>Khách</b>');
  const midnight = calendar.options.eventContent({ timeText: '23:30 - 0:00', event: {
    title: 'Sân 5A · Khách', start: new Date(0), end: new Date(1800000),
    extendedProps: { fieldName: 'Sân 5A' }
  } });
  assert.match(midnight.domNodes[0].className, /fb-schedule-event-tiny/);
  assert.match(read('Styles/gd4c-admin.css'), /\.fb-schedule-event-tiny \.fb-schedule-event-compact\s*\{\s*flex-direction:row/);
  window.emit('pagehide');
  assert.equal(observer.disconnected, true);
});
