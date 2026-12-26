import test from "node:test";
import assert from "node:assert/strict";
import path from "node:path";
import vm from "node:vm";
import { build } from "esbuild";

const scriptPath = path.resolve("src/FootballBooking.Web/Scripts/admin-reports.js");

function createClassList(initial = []) {
  const classes = new Set(initial);
  return {
    add: (...names) => names.forEach((n) => classes.add(n)),
    remove: (...names) => names.forEach((n) => classes.delete(n)),
    contains: (name) => classes.has(name),
    toArray: () => Array.from(classes)
  };
}

function createFakeSection({ url, chartKind, hasEmptyElement = true }) {
  const emptyElement = hasEmptyElement
    ? {
        classList: createClassList(["hidden"]),
        textContent: "Chưa có dữ liệu trong kỳ đã chọn."
      }
    : null;
  const errorElement = {
    classList: createClassList(["hidden"]),
    textContent: "Không tải được biểu đồ."
  };
  const appendedNodes = [];
  const canvasWrapper = {
    classList: createClassList([]),
    appendChild(node) {
      appendedNodes.push(node);
      return node;
    }
  };
  const canvas = {
    dataset: {
      chartUrl: url,
      ...(chartKind ? { chartKind } : {})
    },
    classList: createClassList([]),
    parentElement: canvasWrapper,
    closest(selector) {
      return selector === "section" ? section : null;
    }
  };
  const section = {
    querySelector(selector) {
      if (selector === "[data-chart-error]") return errorElement;
      if (selector === "[data-chart-empty]") return emptyElement ?? appendedNodes.find((n) => n.attributes?.["data-chart-empty"] !== undefined) ?? null;
      return null;
    }
  };

  return { section, canvas, canvasWrapper, emptyElement, errorElement, appendedNodes };
}

async function runAdminReports({ url, chartKind, payload, ok = true }) {
  const createdCharts = [];
  const dom = createFakeSection({ url, chartKind });

  class FakeChart {
    constructor(canvas, config) {
      this.canvas = canvas;
      this.config = config;
      createdCharts.push({ canvas, config });
    }
    destroy() {}
  }

  const bundled = await build({
    entryPoints: [scriptPath],
    bundle: true,
    write: false,
    format: "iife",
    plugins: [
      {
        name: "stub-chartjs",
        setup(build) {
          build.onResolve({ filter: /^chart\.js\/auto$/ }, () => ({
            path: "chart.js/auto",
            namespace: "stub"
          }));
          build.onLoad({ filter: /.*/, namespace: "stub" }, () => ({
            contents: "export default globalThis.__FakeChart;",
            loader: "js"
          }));
        }
      }
    ]
  });

  const code = bundled.outputFiles[0].text;
  const sandbox = {
    __FakeChart: FakeChart,
    console,
    fetch: async () => ({
      ok,
      json: async () => payload
    }),
    document: {
      querySelectorAll(selector) {
        return selector === "[data-report-chart]" ? [dom.canvas] : [];
      },
      createElement() {
        const node = {
          className: "",
          textContent: "",
          attributes: {},
          classList: createClassList([]),
          setAttribute(k, v) {
            this.attributes[k] = v;
          }
        };
        return node;
      }
    }
  };

  vm.runInNewContext(code, sandbox);
  await new Promise((resolve) => setImmediate(resolve));

  return { createdCharts, dom };
}

test("empty revenue waterfall shows empty-state message instead of drawing empty grid", async () => {
  const emptyWaterfallPayload = {
    labels: ["Tiền sân", "Dịch vụ", "Khuyến mãi", "Phí hủy", "Hoàn trả", "Còn phải thu", "Thực thu ròng"],
    datasets: [
      {
        label: "Cơ cấu doanh thu (Thác nước)",
        type: "waterfall",
        data: [0, 0, 0, 0, 0, 0, 0],
        tone: "info",
        waterfallSteps: [
          { label: "Tiền sân", delta: 0, start: 0, end: 0, tone: "success", isTotal: false },
          { label: "Thực thu ròng", delta: 0, start: 0, end: 0, tone: "info", isTotal: true }
        ]
      }
    ]
  };

  const { createdCharts, dom } = await runAdminReports({
    url: "/admin/api/dashboard/revenue-waterfall?from=2026-12-18&to=2026-12-24",
    chartKind: "currency",
    payload: emptyWaterfallPayload
  });

  assert.equal(createdCharts.length, 0, "Should not create a Chart instance when all values are zero");
  assert.equal(dom.canvas.classList.contains("hidden"), true, "Canvas should be hidden when data is empty");
  assert.equal(dom.emptyElement.classList.contains("hidden"), false, "Empty-state message should be visible");
  assert.equal(dom.errorElement.classList.contains("hidden"), true, "Error banner should remain hidden");
});

test("empty booking count chart shows empty-state message instead of drawing empty grid", async () => {
  const emptyBookingsPayload = {
    labels: ["18/12/2026", "19/12/2026", "20/12/2026"],
    datasets: [
      {
        label: "Lượt đặt sân",
        type: "bar",
        data: [0, 0, 0],
        tone: "info"
      }
    ]
  };

  const { createdCharts, dom } = await runAdminReports({
    url: "/admin/api/dashboard/bookings?from=2026-12-18&to=2026-12-20",
    chartKind: "count",
    payload: emptyBookingsPayload
  });

  assert.equal(createdCharts.length, 0, "Should not draw empty booking chart");
  assert.equal(dom.canvas.classList.contains("hidden"), true);
  assert.equal(dom.emptyElement.classList.contains("hidden"), false);
});

test("booking count chart configures integer Y-axis ticks with no decimals or currency suffix", async () => {
  const bookingsPayload = {
    labels: ["18/12/2026", "19/12/2026", "20/12/2026"],
    datasets: [
      {
        label: "Lượt đặt sân",
        type: "bar",
        data: [0, 1, 2],
        tone: "info"
      }
    ]
  };

  const { createdCharts, dom } = await runAdminReports({
    url: "/admin/api/dashboard/bookings?from=2026-12-18&to=2026-12-20",
    chartKind: "count",
    payload: bookingsPayload
  });

  assert.equal(createdCharts.length, 1, "Non-empty booking chart should still render");
  assert.equal(dom.canvas.classList.contains("hidden"), false);
  assert.equal(dom.emptyElement.classList.contains("hidden"), true);

  const yTicks = createdCharts[0].config.options.scales.y.ticks;
  assert.equal(yTicks.precision, 0, "Booking count Y-axis must enforce integer precision");
  assert.equal(yTicks.callback(0.1), "", "Fractional tick 0.1 must not render");
  assert.equal(yTicks.callback(0.2), "", "Fractional tick 0.2 must not render");
  assert.equal(yTicks.callback(2), "2");
  assert.doesNotMatch(String(yTicks.callback(1000)), /₫/, "Booking count axis must never format counts as currency");
});

test("non-empty revenue waterfall chart still renders bars and keeps empty state hidden", async () => {
  const populatedWaterfallPayload = {
    labels: ["Tiền sân", "Khuyến mãi", "Thực thu ròng"],
    datasets: [
      {
        label: "Cơ cấu doanh thu (Thác nước)",
        type: "waterfall",
        data: [300000, -50000, 250000],
        tone: "info",
        waterfallSteps: [
          { label: "Tiền sân", delta: 300000, start: 0, end: 300000, tone: "success", isTotal: false },
          { label: "Khuyến mãi", delta: -50000, start: 300000, end: 250000, tone: "warning", isTotal: false },
          { label: "Thực thu ròng", delta: 250000, start: 0, end: 250000, tone: "info", isTotal: true }
        ]
      }
    ]
  };

  const { createdCharts, dom } = await runAdminReports({
    url: "/admin/api/dashboard/revenue-waterfall?from=2026-12-18&to=2026-12-24",
    chartKind: "currency",
    payload: populatedWaterfallPayload
  });

  assert.equal(createdCharts.length, 1);
  assert.equal(dom.canvas.classList.contains("hidden"), false);
  assert.equal(dom.emptyElement.classList.contains("hidden"), true);
  assert.deepEqual(JSON.parse(JSON.stringify(createdCharts[0].config.data.datasets[0].data)), [
    [0, 300000],
    [300000, 250000],
    [0, 250000]
  ]);
});

test("empty utilization chart shows empty-state message and non-empty utilization formats percentages", async () => {
  const emptyRes = await runAdminReports({
    url: "/admin/api/dashboard/utilization?from=2026-12-01&to=2026-12-24",
    chartKind: "percent",
    payload: {
      labels: ["Sân 5A", "Sân 5B"],
      datasets: [{ label: "Tỷ lệ lấp đầy", type: "bar", data: [0, 0], tone: "active" }]
    }
  });
  assert.equal(emptyRes.createdCharts.length, 0);
  assert.equal(emptyRes.dom.canvas.classList.contains("hidden"), true);
  assert.equal(emptyRes.dom.emptyElement.classList.contains("hidden"), false);

  const populatedRes = await runAdminReports({
    url: "/admin/api/dashboard/utilization?from=2026-12-01&to=2026-12-24",
    chartKind: "percent",
    payload: {
      labels: ["Sân 5A", "Sân 5B"],
      datasets: [{ label: "Tỷ lệ lấp đầy", type: "bar", data: [25, 0], tone: "active" }]
    }
  });
  assert.equal(populatedRes.createdCharts.length, 1);
  assert.equal(populatedRes.dom.canvas.classList.contains("hidden"), false);
  assert.equal(populatedRes.dom.emptyElement.classList.contains("hidden"), true);
  assert.equal(populatedRes.createdCharts[0].config.options.scales.y.ticks.callback(25), "25%");
});

test("revenue waterfall with non-zero offsetting steps still renders even when net total is zero", async () => {
  const offsettingWaterfallPayload = {
    labels: ["Tiền sân", "Còn phải thu", "Thực thu ròng"],
    datasets: [
      {
        label: "Cơ cấu doanh thu (Thác nước)",
        type: "waterfall",
        data: [300000, -300000, 0],
        tone: "info",
        waterfallSteps: [
          { label: "Tiền sân", delta: 300000, start: 0, end: 300000, tone: "success", isTotal: false },
          { label: "Còn phải thu", delta: -300000, start: 300000, end: 0, tone: "warning", isTotal: false },
          { label: "Thực thu ròng", delta: 0, start: 0, end: 0, tone: "info", isTotal: true }
        ]
      }
    ]
  };

  const { createdCharts, dom } = await runAdminReports({
    url: "/admin/api/dashboard/revenue-waterfall?from=2026-12-18&to=2026-12-24",
    chartKind: "currency",
    payload: offsettingWaterfallPayload
  });

  assert.equal(createdCharts.length, 1);
  assert.equal(dom.canvas.classList.contains("hidden"), false);
  assert.equal(dom.emptyElement.classList.contains("hidden"), true);
});
