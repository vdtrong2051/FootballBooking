import test from 'node:test';
import assert from 'node:assert/strict';
import { checkSchedule1024 } from '../../scripts/ui-responsive-audit.mjs';

test('1024px schedule rejects wrapped, tall actions and a preceding panel', () => {
  const broken = { buttons: [{ className: 'fb-button', category: 'standard', text: 'Lọc lịch', lines: 2, height: 58 }],
    calendar: { x: 280, y: 1000, width: 700 }, panel: { x: 280, y: 400 } };
  assert.equal(checkSchedule1024(broken).length, 2);
});

test('1024px schedule accepts single-line actions and a panel below the calendar', () => {
  const fixed = { buttons: [{ className: 'fb-button', category: 'standard', text: 'Lọc lịch', lines: 1, height: 40 }],
    calendar: { x: 90, y: 400, width: 900 }, panel: { x: 90, y: 1000 } };
  assert.deepEqual(checkSchedule1024(fixed), []);
});
