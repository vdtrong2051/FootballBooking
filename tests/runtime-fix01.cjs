// Run the real local application and Chromium checks in the same process session.
// Supply the development connection through the environment. It is never logged.
const { spawn, spawnSync } = require('node:child_process');
const fs = require('node:fs');
const path = require('node:path');
const base = 'http://127.0.0.1:5187';
const evidence = path.resolve('Evidence/FIX-UI-08-10/Fix01');
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
if (!process.env.ConnectionStrings__DefaultConnection) throw new Error('Development connection required.');
fs.mkdirSync(evidence, { recursive: true });
const web = path.resolve('src/FootballBooking.Web');
const app = spawn('dotnet', [path.join(web, 'bin/Debug/net10.0/FootballBooking.Web.dll'), '--urls', base], {
  cwd: web, windowsHide: true, stdio: 'ignore',
  env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Development', SEED_OWNER_ON_STARTUP: process.env.UI_TEST_EMAIL ? 'true' : 'false' }
});
async function main() {
  let ready = false;
  for (let i = 0; i < 150; i++) {
    if (app.exitCode !== null) break;
    try { if ((await fetch(base + '/health')).status === 200) { ready = true; break; } } catch {}
    await sleep(200);
  }
  if (!ready) throw new Error('Local application did not become healthy.');
  const booking = await fetch(base + '/booking', { redirect: 'manual' });
  console.log('/health HTTP 200');
  console.log('/booking HTTP ' + booking.status);
  if (booking.status !== 200) throw new Error('Booking did not render.');
  let cookies;
  if (process.env.UI_TEST_EMAIL && process.env.UI_TEST_PASSWORD) {
    let all;
    for (let i = 0; i < 20; i++) {
      const login = await fetch(base + '/admin/login');
      const html = await login.text();
      const token = html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/)?.[1];
      const jar = login.headers.getSetCookie().map(c => c.split(';')[0]);
      if (!token) throw new Error('Login antiforgery token missing.');
      const response = await fetch(base + '/admin/login', {
        method: 'POST', redirect: 'manual', headers: { Cookie: jar.join('; '), 'Content-Type': 'application/x-www-form-urlencoded' },
        body: new URLSearchParams({ Email: process.env.UI_TEST_EMAIL, Password: process.env.UI_TEST_PASSWORD, __RequestVerificationToken: token })
      });
      if (response.status === 302) { all = [...jar, ...response.headers.getSetCookie().map(c => c.split(';')[0])]; break; }
      await sleep(500);
    }
    if (!all) throw new Error('Local test login failed.');
    // Link only a synthetic booking in the isolated UI database to this test account.
    const email = process.env.UI_TEST_EMAIL;
    if (!/\bDatabase=football_booking_ui_fix01(?:;|$)/i.test(process.env.ConnectionStrings__DefaultConnection) ||
        !/^[a-z0-9-]+@(?:t|example)\.test$/i.test(email) || !process.env.MYSQL_PWD)
      throw new Error('Isolated UI fixture configuration required.');
    const link = spawnSync('mysql', ['--protocol=TCP', '--host=127.0.0.1', '--port=3306', '--user=root',
      '--database=football_booking_ui_fix01', '--execute',
      "UPDATE Bookings b JOIN AspNetUsers u ON u.Email='" + email +
      "' SET b.CustomerUserId=u.Id WHERE b.BookingCode='FB-20260726-005'"], { stdio: 'ignore', windowsHide: true });
    if (link.status !== 0) throw new Error('Could not link synthetic payment history fixture.');
    const schedule = await fetch(base + '/admin/schedule', { headers: { Cookie: all.join('; ') }, redirect: 'manual' });
    console.log('Authenticated schedule HTTP ' + schedule.status);
    cookies = JSON.stringify(all.map(c => { const i = c.indexOf('='); return { name: c.slice(0, i), value: c.slice(i + 1), url: base }; }));
    console.log('Local test login PASS');
  }
  const browser = spawn(process.execPath, ['tests/browser-ui.cjs'], {
    windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'],
    env: { ...process.env, UI_TEST_URL: base, UI_TEST_OUTPUT: path.join(evidence, 'Screenshots/After'), ...(cookies ? { UI_TEST_COOKIES: cookies } : {}) }
  });
  browser.stdout.pipe(process.stdout);
  browser.stderr.pipe(process.stderr);
  const code = await new Promise(resolve => browser.on('exit', resolve));
  if (code !== 0) process.exitCode = code || 1;
}
main().catch(error => { console.error(error.message); process.exitCode = 1; }).finally(() => app.kill());
