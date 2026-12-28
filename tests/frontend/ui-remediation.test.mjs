import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";

const read = path => fs.readFileSync("src/FootballBooking.Web/" + path, "utf8");
test("shared flash supports accessible success, warning and error", () => {
  const flash = read("Views/Shared/Partials/_FlashMessage.cshtml");
  for (const tone of ["SuccessMessage", "WarningMessage", "ErrorMessage"]) assert.ok(flash.includes(tone));
  assert.match(flash, /role=/);
});
test("confirmation validates through requestSubmit and renders text safely", () => {
  const script = read("Scripts/site.js");
  assert.ok(script.includes("requestSubmit(submitter"));
  assert.match(script, /textContent = trigger.dataset.confirmTrigger/);
  assert.ok(!script.includes("innerHTML") && !script.includes("eval("));
  assert.match(script, /cancel.focus/);
});
test("calendar observes container and adapts event labels to available space", () => {
  assert.match(read("Scripts/admin-schedule.js"), /ResizeObserver/);
  assert.match(read("Scripts/admin-schedule.js"), /calendar.updateSize/);
  assert.match(read("Styles/gd4c-admin.css"), /@container \(max-width: 90px\)/);
  assert.match(read("Scripts/admin-schedule.js"), /setAttribute\("aria-label", details\)/);
});
test("empty zone clears selection and announces empty state", () => {
  const view = read("Views/Booking/Create.cshtml");
  assert.match(view, /field.selectedIndex = eligible.length/);
  assert.match(view, /booking-zone-empty/);
});
test("layouts render flash once and the sidebar exposes its expanded state", () => {
  for (const layout of ["Views/Shared/_PublicLayout.cshtml", "Areas/Admin/Views/Shared/_AdminLayout.cshtml"]) {
    assert.equal((read(layout).match(/_FlashMessage/g) || []).length, 1);
  }
  assert.match(read("Scripts/site.js"), /setAttribute\("aria-expanded"/);
  assert.match(read("Styles/responsive-actions.css"), /\.fb4c-sidebar:not\(\.is-expanded\)/);
});
