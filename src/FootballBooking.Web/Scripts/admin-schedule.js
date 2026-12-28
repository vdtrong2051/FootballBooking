import { Calendar } from "@fullcalendar/core";
import dayGridPlugin from "@fullcalendar/daygrid";
import interactionPlugin from "@fullcalendar/interaction";
import timeGridPlugin from "@fullcalendar/timegrid";
import viLocale from "@fullcalendar/core/locales/vi";

const calendarElement = document.getElementById("admin-schedule-calendar");

const isoDateInput = document.getElementById("date");
const dateDisplay = document.getElementById("schedule-date-display");
const dateLabel = document.getElementById("schedule-date-label");
if (isoDateInput && dateDisplay && dateLabel) {
  const syncDate = () => {
    const match = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(dateDisplay.value.trim());
    const day = Number(match?.[1]), month = Number(match?.[2]), year = Number(match?.[3]);
    const parsed = new Date(0);
    parsed.setUTCFullYear(year, month - 1, day);
    const valid = !!match && year > 0 && parsed.getUTCFullYear() === year &&
      parsed.getUTCMonth() === month - 1 && parsed.getUTCDate() === day;
    isoDateInput.value = valid ? `${match[3]}-${match[2]}-${match[1]}` : "";
    dateDisplay.setCustomValidity(valid ? "" : "Vui lòng nhập ngày hợp lệ theo định dạng dd/MM/yyyy.");
    return valid;
  };
  isoDateInput.hidden = true;
  dateDisplay.hidden = false;
  dateLabel.htmlFor = dateDisplay.id;
  dateDisplay.addEventListener("input", syncDate);
  isoDateInput.form?.addEventListener("submit", event => {
    if (!syncDate()) { event.preventDefault(); dateDisplay.reportValidity(); }
  });
}

const vietnameseButtons = {
  today: "Hôm nay",
  month: "Tháng",
  week: "Tuần",
  day: "Ngày",
  list: "Danh sách",
};

if (calendarElement) {
  const eventsUrl = calendarElement.dataset.eventsUrl;
  const createUrl = calendarElement.dataset.createUrl || "/admin/bookings/create";
  const fieldId = calendarElement.dataset.fieldId;
  const status = calendarElement.dataset.status;
  const initialDate = calendarElement.dataset.initialDate;
  const calendarError = document.getElementById("fb4c-calendar-error");
  let compactView = window.matchMedia("(max-width: 767px)").matches;
  const businessNowIso = (() => {
    const formatter = new Intl.DateTimeFormat("en-GB", {
      timeZone: "Asia/Ho_Chi_Minh",
      year: "numeric",
      month: "2-digit",
      day: "2-digit",
      hour: "2-digit",
      minute: "2-digit",
      second: "2-digit",
      hourCycle: "h23",
    });
    const p = Object.fromEntries(formatter.formatToParts(new Date()).map(x => [x.type, x.value]));
    return `${p.year}-${p.month}-${p.day}T${p.hour}:${p.minute}:${p.second}`;
  })();

  const calendar = new Calendar(calendarElement, {
    plugins: [dayGridPlugin, timeGridPlugin, interactionPlugin],
    initialView: compactView ? "timeGridDay" : "timeGridWeek",
    initialDate,
    now: businessNowIso,
    locale: viLocale,
    firstDay: 1,
    nowIndicator: true,
    selectable: true,
    allDaySlot: false,
    slotMinTime: "06:00:00",
    slotMaxTime: "24:00:00",
    slotDuration: "00:30:00",
    slotEventOverlap: false,
    height: "auto",
    expandRows: true,
    windowResize: () => {
      const small = window.matchMedia("(max-width: 767px)").matches;
      if (small === compactView) return;
      compactView = small;
      calendar.setOption("headerToolbar", {
        left: "prev,next today",
        center: "title",
        right: small ? "timeGridDay,dayGridMonth" : "dayGridMonth,timeGridWeek,timeGridDay",
      });
      calendar.changeView(small ? "timeGridDay" : "timeGridWeek");
    },
    headerToolbar: {
      left: "prev,next today",
      center: "title",
      right: compactView ? "timeGridDay,dayGridMonth" : "dayGridMonth,timeGridWeek,timeGridDay",
    },
    buttonText: vietnameseButtons,
    eventDataTransform: (event) => {
      const tone = (event.classNames || []).find(name => name.startsWith("fb-calendar-event-")) || "fb-calendar-event-neutral";
      const probe = document.createElement("span");
      probe.className = tone;
      probe.hidden = true;
      calendarElement.append(probe);
      const style = getComputedStyle(probe);
      const colors = { backgroundColor: style.backgroundColor, borderColor: style.borderColor, textColor: style.color };
      probe.remove();
      return { ...event, ...colors };
    },
    eventContent: (info) => {
      const props = info.event.extendedProps;
      const prefix = props.fieldName ? props.fieldName + " · " : "";
      const name = info.event.title.startsWith(prefix) ? info.event.title.slice(prefix.length) : info.event.title;
      const body = document.createElement("div");
      const duration = info.event.start && info.event.end ? info.event.end - info.event.start : 0;
      body.className = "fb-schedule-event-content"
        + (duration > 0 && duration <= 3600000 ? " fb-schedule-event-short" : "")
        + (duration > 0 && duration <= 1800000 ? " fb-schedule-event-tiny" : "");
      const full = document.createElement("div");
      full.className = "fb-schedule-event-full";
      const time = document.createElement("span");
      time.className = "fb-schedule-event-time";
      time.textContent = info.timeText;
      const customer = document.createElement("strong");
      customer.className = "fb-schedule-event-name";
      customer.textContent = name;
      const detail = document.createElement("span");
      detail.className = "fb-schedule-event-detail";
      detail.textContent = [props.fieldName, props.status].filter(Boolean).join(" · ");
      full.append(time, customer, detail);
      const compact = document.createElement("div");
      compact.className = "fb-schedule-event-compact";
      const startText = info.timeText.match(/\d{1,2}:\d{2}/)?.[0] || info.timeText;
      const compactTime = document.createElement("span");
      compactTime.textContent = startText;
      const compactField = document.createElement("strong");
      compactField.textContent = props.fieldName || name;
      compact.append(compactTime, compactField);
      const timeOnly = document.createElement("span");
      timeOnly.className = "fb-schedule-event-time-only";
      timeOnly.textContent = startText;
      const marker = document.createElement("span");
      marker.className = "fb-schedule-event-marker";
      marker.textContent = "●";
      marker.setAttribute("aria-hidden", "true");
      body.append(full, compact, timeOnly, marker);
      return { domNodes: [body] };
    },
    events: (info, successCallback, failureCallback) => {
      const url = new URL(eventsUrl, window.location.origin);
      url.searchParams.set("start", info.startStr);
      url.searchParams.set("end", info.endStr);
      if (fieldId) {
        url.searchParams.set("fieldId", fieldId);
      }
      if (status) {
        url.searchParams.set("status", status);
      }

      fetch(url, { headers: { Accept: "application/json" } })
        .then((response) => {
          if (!response.ok) {
            throw new Error("Không tải được lịch sân.");
          }

          return response.json();
        })
        .then((events) => {
          if (calendarError) {
            calendarError.hidden = true;
            calendarError.textContent = "";
          }
          successCallback(events);
        })
        .catch((error) => {
          // Keep FullCalendar mounted: display a separate accessible error instead.
          if (calendarError) {
            calendarError.textContent = error.message;
            calendarError.hidden = false;
          }
          failureCallback(error);
        });
    },
    dateClick: (info) => {
      // FullCalendar events use floating Asia/Ho_Chi_Minh ISO strings. Parse dateStr directly
      // so the selected business date/time never shifts when the browser runs in another timezone.
      const match = /^(\d{4}-\d{2}-\d{2})(?:T(\d{2}):(\d{2}))?/.exec(info.dateStr || "");
      const yyyyMmDd = match
        ? match[1]
        : `${info.date.getFullYear()}-${String(info.date.getMonth() + 1).padStart(2, "0")}-${String(info.date.getDate()).padStart(2, "0")}`;
      const startMinute = match && match[2] !== undefined
        ? Number(match[2]) * 60 + Number(match[3])
        : info.date.getHours() * 60 + info.date.getMinutes();
      const targetUrl = new URL(createUrl, window.location.origin);
      if (fieldId) {
        targetUrl.searchParams.set("fieldId", fieldId);
      }
      targetUrl.searchParams.set("date", yyyyMmDd);
      if (startMinute >= 0 && startMinute < 1440) {
        targetUrl.searchParams.set("startMinute", String(startMinute));
      }
      window.location.assign(targetUrl.toString());
    },
    eventClick: (info) => {
      if (info.event.url) {
        info.jsEvent.preventDefault();
        window.location.assign(info.event.url);
      }
    },
    eventDidMount: (info) => {
      const props = info.event.extendedProps;
      const details = [
        info.event.title,
        info.timeText,
        props.status,
        props.description,
        props.customerPhone ? `SĐT: ${props.customerPhone}` : null,
        props.paymentStatusLabel ? `TT: ${props.paymentStatusLabel}` : null,
      ]
        .filter(Boolean)
        .join(" | ");
      if (details) {
        info.el.setAttribute("title", details);
        info.el.setAttribute("aria-label", details);
      }
    },
  });

  calendar.render();
  if (typeof ResizeObserver !== "undefined") {
    let lastWidth = 0;
    let frame = 0;
    const observer = new ResizeObserver(entries => {
      const width = Math.round(entries[0]?.contentRect.width || 0);
      if (!width || width === lastWidth) return;
      lastWidth = width;
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(() => calendar.updateSize());
    });
    observer.observe(calendarElement);
    window.addEventListener("pagehide", () => { observer.disconnect(); cancelAnimationFrame(frame); }, { once: true });
  }
}
