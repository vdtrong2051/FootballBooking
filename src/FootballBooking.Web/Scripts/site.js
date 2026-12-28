import "preline";

const initializePreline = () => {
  if (window.HSStaticMethods?.autoInit) {
    window.HSStaticMethods.autoInit();
  }
};

import { initializeAccountCenter } from "./account-center.js";

document.addEventListener("DOMContentLoaded", () => {
  initializePreline();
  initializeAccountCenter();
  const sidebar = document.getElementById("admin-desktop-sidebar");
  const toggle = sidebar?.querySelector("[data-sidebar-toggle]");
  if (sidebar && toggle) {
    const setExpanded = expanded => {
      sidebar.classList.toggle("is-expanded", expanded);
      toggle.setAttribute("aria-expanded", String(expanded));
      toggle.setAttribute("aria-label", expanded ? "Thu gọn menu quản trị" : "Mở rộng menu quản trị");
      toggle.title = expanded ? "Thu gọn menu quản trị" : "Mở rộng menu quản trị";
    };
    toggle.addEventListener("click", () => setExpanded(!sidebar.classList.contains("is-expanded")));
    window.matchMedia("(min-width: 1024px) and (max-width: 1279px)")
      .addEventListener("change", () => setExpanded(false));
  }
});

document.addEventListener("DOMContentLoaded", () => {
  document.querySelectorAll("[data-dismiss-flash]").forEach(button =>
    button.addEventListener("click", () => button.closest("[data-flash]")?.remove()));
  const dialog = document.querySelector("[data-confirm-dialog]");
  if (!dialog?.showModal) return;
  let pending = null;
  const bypass = new WeakSet();
  const submitted = new WeakSet();
  const cancel = dialog.querySelector("[data-confirm-cancel]");
  document.addEventListener("submit", event => {
    const form = event.target;
    if (!(form instanceof HTMLFormElement)) return;
    if (submitted.has(form)) { event.preventDefault(); return; }
    if (bypass.has(form)) { submitted.add(form); return; }
    const trigger = event.submitter?.closest("[data-confirm-trigger]") || (form.matches("[data-confirm-trigger]") ? form : null);
    if (!trigger) return;
    event.preventDefault();
    pending = { form, submitter: event.submitter, focus: document.activeElement };
    dialog.querySelector("[data-confirm-message]").textContent = trigger.dataset.confirmTrigger || "Bạn có chắc chắn muốn tiếp tục?";
    dialog.showModal();
    cancel.focus();
  });
  cancel.addEventListener("click", () => dialog.close());
  dialog.querySelector("[data-confirm-accept]").addEventListener("click", () => {
    if (!pending) return;
    const { form, submitter } = pending;
    dialog.close();
    bypass.add(form);
    try { form.requestSubmit(submitter || undefined); } finally { bypass.delete(form); }
  });
  dialog.addEventListener("close", () => {
    pending?.focus?.focus();
    pending = null;
  });
  window.addEventListener("pageshow", () => document.querySelectorAll("form[data-confirm-trigger]").forEach(form => submitted.delete(form)));
});
