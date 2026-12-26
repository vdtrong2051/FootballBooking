const test = require('node:test');
const assert = require('node:assert/strict');
const display = require('../src/FootballBooking.Web/wwwroot/js/display-format.js');

test('Vietnamese money, discounts and business timestamps', () => {
  assert.equal(display.money(1500000), '1.500.000 ₫');
  assert.equal(display.money(1234567890123), '1.234.567.890.123 ₫');
  assert.equal(display.discount(0), '0 ₫');
  assert.equal(display.discount(50000), '-50.000 ₫');
  assert.equal(display.minute(1110), '18:30');
  assert.equal(display.timestamp('2026-12-25T20:30:00Z'), '26/12/2026 03:30');
});
