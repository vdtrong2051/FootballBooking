// Writes Vercel's Build Output: static files from wwwroot, everything else proxied to the backend.
// The pages are Razor views rendered by ASP.NET Core, so there is no index.html to serve.
import { cp, mkdir, rm, writeFile } from "node:fs/promises";

const value = process.env.BACKEND_URL?.trim();
if (!value) throw new Error("Thiếu biến môi trường BACKEND_URL (URL công khai của Render).");
const backend = new URL(value);
if (backend.protocol !== "https:") throw new Error("BACKEND_URL phải bắt đầu bằng https://");

const output = ".vercel/output";
await rm(output, { recursive: true, force: true });
await mkdir(output, { recursive: true });
await cp("src/FootballBooking.Web/wwwroot", `${output}/static`, {
  recursive: true,
  filter: (source) => !source.endsWith(".map"),
});
await writeFile(`${output}/config.json`, JSON.stringify({
  version: 3,
  routes: [
    { handle: "filesystem" },
    { src: "/(.*)", dest: `${backend.origin}/$1` },
  ],
}, null, 2));
console.log(`Vercel output ready, proxying to ${backend.origin}`);
