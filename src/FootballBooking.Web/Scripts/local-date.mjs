export function vietnameseDateToIso(value) {
  const match = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(value.trim());
  if (!match) return null;
  const [, dayText, monthText, yearText] = match;
  const day = Number(dayText), month = Number(monthText), year = Number(yearText);
  const date = new Date(0);
  date.setUTCFullYear(year, month - 1, day);
  return year > 0 && date.getUTCFullYear() === year && date.getUTCMonth() === month - 1 && date.getUTCDate() === day
    ? `${yearText}-${monthText}-${dayText}` : null;
}

export function initializeLocalDates(document) {
  for (const source of document.querySelectorAll('input[type=date][data-local-date]')) {
    if (!source.id) continue;
    const display = document.createElement('input');
    display.type = 'text';
    display.id = source.id + '-display';
    display.className = source.className;
    display.inputMode = 'numeric';
    display.autocomplete = 'off';
    display.placeholder = 'dd/MM/yyyy';
    display.required = source.required || source.hasAttribute('data-local-date-required');
    display.value = /^\d{4}-\d{2}-\d{2}$/.test(source.value) ? source.value.split('-').reverse().join('/') : '';
    const sync = () => {
      const iso = vietnameseDateToIso(display.value);
      const valid = !!iso || (!display.required && !display.value.trim());
      source.value = iso || '';
      display.setCustomValidity(valid ? '' : 'Vui lòng nhập ngày hợp lệ theo định dạng dd/MM/yyyy.');
      return valid;
    };
    for (const label of [...(source.labels || [])]) label.htmlFor = display.id;
    source.after(display);
    source.hidden = true;
    display.addEventListener('input', sync);
    source.form?.addEventListener('submit', event => {
      if (!sync()) { event.preventDefault(); display.reportValidity(); }
    });
  }
}
