((root) => {
  const wholeNumber = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 0 });
  const decimalNumber = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 3 });
  const parts = new Intl.DateTimeFormat('en-GB', {
    timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit',
    hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
  });
  const number = value => decimalNumber.format(Number(value) || 0);
  const money = value => `${wholeNumber.format(Number(value) || 0)} ₫`;
  const discount = value => Number(value) > 0 ? money(-Number(value)) : money(0);
  const minute = value => `${String(Math.floor(value / 60)).padStart(2, '0')}:${String(value % 60).padStart(2, '0')}`;
  function timestamp(value) {
    const fields = Object.fromEntries(parts.formatToParts(new Date(value)).map(part => [part.type, part.value]));
    return `${fields.day}/${fields.month}/${fields.year} ${fields.hour}:${fields.minute}`;
  }
  const display = { number, money, discount, minute, timestamp };
  if (typeof module !== 'undefined' && module.exports) module.exports = display;
  else root.VietnameseDisplay = display;
})(globalThis);
