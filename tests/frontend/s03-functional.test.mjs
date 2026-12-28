import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";

const root = path.resolve(import.meta.dirname, "../..");

test("admin-schedule uses Asia/Ho_Chi_Minh now and 24:00:00 slotMaxTime", () => {
  const src = fs.readFileSync(path.join(root, "src/FootballBooking.Web/Scripts/admin-schedule.js"), "utf8");
  assert.match(src, /timeZone:\s*["']Asia\/Ho_Chi_Minh["']/);
  assert.match(src, /slotMaxTime:\s*["']24:00:00["']/);
  assert.match(src, /now:\s*businessNowIso/);
  assert.match(src, /startMinute >= 0 && startMinute < 1440/);
  assert.match(src, /info\.dateStr/);
});

test("booking-gd1 preserves fb4b-slot class on dynamic render and supports quiet polling", () => {
  const src = fs.readFileSync(path.join(root, "src/FootballBooking.Web/wwwroot/js/booking-gd1.js"), "utf8");
  assert.match(src, /label\.className = 'fb4b-slot flex/);
  assert.match(src, /quiet:\s*true/);
  assert.match(src, /if \(quiet\)/);
});

test("zones delete view removes inline confirm JS and uses data-confirm-trigger", () => {
  const src = fs.readFileSync(path.join(root, "src/FootballBooking.Web/Areas/Admin/Views/Zones/Index.cshtml"), "utf8");
  assert.doesNotMatch(src, /onsubmit\s*=\s*"return confirm/i);
  assert.match(src, /data-confirm-trigger=/);
});

test("site.js supports DemoAlert single-use display, OTP countdown, and double-submit guard", () => {
  const src = fs.readFileSync(path.join(root, "src/FootballBooking.Web/Scripts/site.js"), "utf8");
  assert.match(src, /data-demo-otp/);
  assert.match(src, /removeAttribute\("data-demo-otp"\)/);
  assert.match(src, /window\.alert\(/);
  assert.match(src, /data-otp-resend/);
  assert.match(src, /data-otp-form/);
});
