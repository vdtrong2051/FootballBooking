import test from 'node:test';
import assert from 'node:assert/strict';
import { vietnameseDateToIso } from '../../src/FootballBooking.Web/Scripts/local-date.mjs';

test('Vietnamese dates convert to ISO without accepting rollover or ambiguous input', () => {
  assert.equal(vietnameseDateToIso('29/02/2028'), '2028-02-29');
  assert.equal(vietnameseDateToIso(' 25/07/2026 '), '2026-07-25');
  for (const value of ['29/02/2026', '31/04/2026', '00/01/2026', '12/13/2026', '2026-07-25', 'abc'])
    assert.equal(vietnameseDateToIso(value), null);
});
