import Chart from "chart.js/auto";
import display from "../wwwroot/js/display-format.js";

const palette = {
  success: { border: "#15803d", background: "rgba(21, 128, 61, 0.24)" },
  info: { border: "#1d4ed8", background: "rgba(29, 78, 216, 0.26)" },
  active: { border: "#0f766e", background: "rgba(15, 118, 110, 0.24)" },
  warning: { border: "#d97706", background: "rgba(217, 119, 6, 0.24)" },
  danger: { border: "#dc2626", background: "rgba(220, 38, 38, 0.24)" }
};

const resolveChartKind = (canvas, payload) => {
  const explicit = canvas.dataset.chartKind;
  if (explicit === "currency" || explicit === "count" || explicit === "percent") {
    return explicit;
  }

  const url = String(canvas.dataset.chartUrl || "");
  if (url.includes("/bookings")) return "count";
  if (url.includes("/utilization")) return "percent";

  const firstDataset = payload?.datasets?.[0];
  if (firstDataset?.type === "waterfall" || Array.isArray(firstDataset?.waterfallSteps)) {
    return "currency";
  }

  return "currency";
};

const formatCurrency = (value) => {
  const num = Number(value) || 0;
  return display.money(num);
};

const formatValueByKind = (value, kind) => {
  const num = Number(value) || 0;
  if (kind === "count") {
    return Math.round(num).toLocaleString("vi-VN");
  }
  if (kind === "percent") {
    return `${num.toLocaleString("vi-VN")}%`;
  }
  return formatCurrency(num);
};

const formatTickByKind = (value, kind) => {
  const num = Number(value);
  if (!Number.isFinite(num) || !Number.isInteger(num)) {
    return "";
  }
  return formatValueByKind(num, kind);
};

const formatSignedValue = (value, kind) => {
  const num = Number(value) || 0;
  const prefix = num > 0 ? "+" : "";
  return `${prefix}${formatValueByKind(num, kind)}`;
};

const hasChartData = (payload) => {
  if (!payload || !Array.isArray(payload.labels) || payload.labels.length === 0) {
    return false;
  }
  if (!Array.isArray(payload.datasets) || payload.datasets.length === 0) {
    return false;
  }

  return payload.datasets.some((dataset) => {
    if (Array.isArray(dataset.waterfallSteps) && dataset.waterfallSteps.length > 0) {
      return dataset.waterfallSteps.some((step) => {
        const delta = Number(step?.delta ?? 0);
        const start = Number(step?.start ?? 0);
        const end = Number(step?.end ?? 0);
        return (Number.isFinite(delta) && delta !== 0)
          || (Number.isFinite(start) && start !== 0)
          || (Number.isFinite(end) && end !== 0);
      });
    }

    if (!Array.isArray(dataset.data) || dataset.data.length === 0) {
      return false;
    }

    return dataset.data.some((val) => {
      const num = Number(val ?? 0);
      return Number.isFinite(num) && num !== 0;
    });
  });
};

const ensureEmptyElement = (canvas) => {
  const section = canvas.closest("section");
  const existing = section?.querySelector("[data-chart-empty]");
  if (existing) {
    return existing;
  }

  const created = document.createElement("div");
  created.className = "fb4c-chart-empty";
  created.setAttribute("data-chart-empty", "");
  created.setAttribute("role", "status");
  created.textContent = "Chưa có dữ liệu trong kỳ đã chọn.";
  canvas.parentElement?.appendChild(created);
  return created;
};

const buildWaterfallDataset = (dataset) => {
  const steps = Array.isArray(dataset.waterfallSteps) && dataset.waterfallSteps.length > 0
    ? dataset.waterfallSteps
    : (dataset.data || []).map((val, idx, arr) => {
        const prev = arr.slice(0, idx).reduce((sum, item) => sum + Number(item || 0), 0);
        const delta = Number(val || 0);
        return {
          label: `#${idx + 1}`,
          delta,
          start: prev,
          end: prev + delta,
          tone: delta >= 0 ? "success" : "danger",
          isTotal: false
        };
      });

  const borderColors = steps.map((step) => {
    if (step.isTotal) return palette.info.border;
    return step.delta >= 0 ? palette.success.border : palette.danger.border;
  });

  const backgroundColors = steps.map((step) => {
    if (step.isTotal) return palette.info.background;
    return step.delta >= 0 ? palette.success.background : palette.danger.background;
  });

  return {
    type: "bar",
    label: dataset.label || "Biểu đồ thác nước",
    data: steps.map((step) => [step.start, step.end]),
    waterfallSteps: steps,
    borderColor: borderColors,
    backgroundColor: backgroundColors,
    borderWidth: 2,
    borderRadius: 4,
    borderSkipped: false
  };
};

const buildDataset = (dataset) => {
  if (dataset.type === "waterfall" || Array.isArray(dataset.waterfallSteps)) {
    return buildWaterfallDataset(dataset);
  }

  const colors = palette[dataset.tone] || palette.info;
  return {
    type: dataset.type || "bar",
    label: dataset.label,
    data: dataset.data,
    borderColor: colors.border,
    backgroundColor: colors.background,
    borderWidth: 2,
    borderRadius: dataset.type === "bar" ? 4 : 0,
    tension: 0.28,
    fill: dataset.type === "line"
  };
};

const toMonthlyPayload = (payload) => {
  const monthTotals = new Map();
  payload.labels.forEach((label, index) => {
    const parts = String(label).split("/");
    const month = parts.length === 3 ? Number(parts[1]) : Number.NaN;
    if (!Number.isFinite(month)) {
      return;
    }

    const monthLabel = `Tháng ${month}`;
    const stepDelta = payload.datasets[0]?.waterfallSteps?.[index]?.delta ?? payload.datasets[0]?.data[index] ?? 0;
    monthTotals.set(monthLabel, (monthTotals.get(monthLabel) || 0) + Number(stepDelta));
  });

  const steps = [];
  let running = 0;
  for (const [label, delta] of monthTotals.entries()) {
    const start = running;
    running += delta;
    steps.push({
      label,
      delta,
      start,
      end: running,
      tone: delta >= 0 ? "success" : "danger",
      isTotal: false
    });
  }

  steps.push({
    label: "Tổng quý",
    delta: running,
    start: 0,
    end: running,
    tone: "info",
    isTotal: true
  });

  return {
    labels: steps.map((s) => s.label),
    datasets: payload.datasets.map((dataset) => ({
      ...dataset,
      type: "waterfall",
      data: steps.map((s) => s.delta),
      waterfallSteps: steps
    }))
  };
};

const renderChart = async (canvas) => {
  const url = canvas.dataset.chartUrl;
  const section = canvas.closest("section");
  const errorElement = section?.querySelector("[data-chart-error]");
  const emptyElement = section?.querySelector("[data-chart-empty]");

  try {
    const response = await fetch(url, { headers: { Accept: "application/json" } });
    if (!response.ok) {
      throw new Error("Không tải được dữ liệu biểu đồ.");
    }

    const rawPayload = await response.json();
    const payload = canvas.dataset.chartMode === "quarter-monthly" ? toMonthlyPayload(rawPayload) : rawPayload;
    const chartKind = resolveChartKind(canvas, payload);

    if (!hasChartData(payload)) {
      canvas.classList.add("hidden");
      errorElement?.classList.add("hidden");
      const emptyBox = emptyElement || ensureEmptyElement(canvas);
      emptyBox?.classList.remove("hidden");
      return;
    }

    canvas.classList.remove("hidden");
    emptyElement?.classList.add("hidden");
    errorElement?.classList.add("hidden");

    const yScale = {
      beginAtZero: true,
      ticks: {
        color: "#64748b",
        precision: 0,
        callback: (value) => formatTickByKind(value, chartKind)
      },
      grid: { color: "#e2e8f0" }
    };

    if (chartKind === "percent") {
      yScale.suggestedMax = 100;
    }

    new Chart(canvas, {
      data: {
        labels: payload.labels,
        datasets: payload.datasets.map(buildDataset)
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        interaction: {
          intersect: false,
          mode: "index"
        },
        plugins: {
          legend: {
            labels: {
              boxWidth: 10,
              color: "#334155",
              font: { family: "Inter, system-ui, sans-serif" }
            }
          },
          tooltip: {
            callbacks: {
              label: (context) => {
                const steps = context.dataset.waterfallSteps;
                if (Array.isArray(steps) && steps[context.dataIndex]) {
                  const step = steps[context.dataIndex];
                  if (step.isTotal) {
                    return `${step.label}: ${formatValueByKind(step.end, chartKind)}`;
                  }
                  return `${step.label}: ${formatSignedValue(step.delta, chartKind)} (Lũy kế: ${formatValueByKind(step.end, chartKind)})`;
                }

                const formatted = formatValueByKind(context.parsed.y, chartKind);
                return chartKind === "count"
                  ? `${context.dataset.label}: ${formatted} lượt`
                  : `${context.dataset.label}: ${formatted}`;
              }
            }
          }
        },
        scales: {
          x: {
            ticks: { color: "#64748b", maxRotation: 0, autoSkip: true },
            grid: { color: "#e2e8f0" }
          },
          y: yScale
        }
      }
    });
  } catch {
    errorElement?.classList.remove("hidden");
  }
};

document.querySelectorAll("[data-report-chart]").forEach((canvas) => {
  renderChart(canvas);
});
