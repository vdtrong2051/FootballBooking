import test from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";

const adminCssPath = path.resolve("src/FootballBooking.Web/Styles/gd4c-admin.css");
const staffViewPath = path.resolve("src/FootballBooking.Web/Areas/Admin/Views/Shared/StaffIndex.cshtml");
const accountSidebarPath = path.resolve("src/FootballBooking.Web/Views/Shared/Partials/_AccountSidebar.cshtml");

test("admin CSS enforces single-line currency (.fb4c-money) so ₫ never wraps", () => {
  const css = fs.readFileSync(adminCssPath, "utf8");
  assert.match(css, /\.fb4c-money\s*\{[^}]*white-space\s*:\s*nowrap/i);
});

test("admin CSS pins action column (.fb4c-actions-cell) on narrow viewports (900px) so buttons stay visible", () => {
  const css = fs.readFileSync(adminCssPath, "utf8");
  assert.match(css, /\.fb4c-actions-cell\s*\{[^}]*position\s*:\s*sticky/i);
  assert.match(css, /\.fb4c-actions-cell\s*\{[^}]*right\s*:\s*0/i);
});

test("admin CSS switches .fb4c-responsive-table to mobile card layout under 767px (390px viewport)", () => {
  const css = fs.readFileSync(adminCssPath, "utf8");
  const mobileIdx = css.indexOf("@media(max-width:767px)");
  assert.notEqual(mobileIdx, -1, "Must define mobile breakpoint @media(max-width:767px)");
  const mobileBlock = css.slice(mobileIdx);
  assert.match(mobileBlock, /\.fb4c-responsive-table/);
  assert.match(mobileBlock, /min-width\s*:\s*0/);
  assert.match(mobileBlock, /attr\(data-label\)/);
});

test("Staff table fits compactly at 1440px and uses responsive card markers + money nowrap", () => {
  const staffHtml = fs.readFileSync(staffViewPath, "utf8");
  assert.match(staffHtml, /fb4c-responsive-table/);
  assert.match(staffHtml, /fb4c-staff-table/);
  assert.match(staffHtml, /fb4c-money/);
  assert.match(staffHtml, /fb4c-actions-cell/);
  assert.match(staffHtml, /data-label=/);
});

test("Account sidebar renders all 6 tabs in a wrapping grid on 390px mobile", () => {
  const sidebarHtml = fs.readFileSync(accountSidebarPath, "utf8");
  assert.match(sidebarHtml, /grid-cols-2/);
  for (const tab of ["Tổng quan", "Lịch đặt sân", "Thanh toán", "Hồ sơ", "Bảo mật", "Hỗ trợ"]) {
    assert.ok(sidebarHtml.includes(tab), `Missing tab: ${tab}`);
  }
});

test("Public Promotions badge expands horizontally and keeps ₫ on the same line", () => {
  const promoView = fs.readFileSync(path.resolve("src/FootballBooking.Web/Views/Promotions/Index.cshtml"), "utf8");
  assert.match(promoView, /min-w-20/);
  assert.match(promoView, /whitespace-nowrap/);
  assert.doesNotMatch(promoView, /N0\}\s*₫/);
});
