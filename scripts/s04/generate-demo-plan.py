"""Regenerate the deterministic S04 plan inside the additive MySQL script."""
from collections import defaultdict
from datetime import date, timedelta
from pathlib import Path
import hashlib
import uuid

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / "db" / "seed_demo_2026_11_12.sql"
FIELDS = ("F5A", "F5B", "F7A")
GUESTS = ("Phạm Anh Khoa", "Võ Minh Đức", "Đặng Thành Long", "Bùi Quang Khải",
          "Hoàng Gia Bảo", "Ngô Hải Đăng", "Đỗ Nhật Minh", "Mai Quốc Việt")


def quote(value):
    return "NULL" if value is None else "'" + str(value).replace("'", "''") + "'"


def stable_id(key):
    digest = hashlib.sha256(f"footballbooking:s04-v1:{key}".encode()).hexdigest()
    return str(uuid.UUID(hex=digest[:32]))


def rows():
    result = []
    for first, days, count in ((date(2026, 11, 1), 30, 140),
                               (date(2026, 12, 1), 28, 150),
                               (date(2026, 12, 29), 8, 10)):
        slots = defaultdict(int)
        future = first.month == 12 and first.day == 29
        for i in range(count):
            day = first + timedelta(days=i * days // count)
            slot = slots[day]
            slots[day] += 1
            starts = (1080, 1200) if future else (420, 600, 900, 1080, 1200, 1260)
            if day == date(2026, 12, 28):
                starts = (360, 420, 480, 540, 600, 660)
            start = starts[slot]
            field = FIELDS[(i + slot) % len(FIELDS)]
            customer = f"customer{1 + i % 5:02}" if i % 3 != 0 else None
            scenario = "COMPLETE"
            end = start + 60
            # Two different fields share a start time for calendar concurrency QA.
            if day == date(2026, 11, 17) and slot == 1:
                start, end = 420, 480
            if future:
                scenario = "PENDING" if i < 3 else "DEPOSIT" if i < 7 else "PAID"
                customer = "customer05" if i % 2 else None
            elif day.month == 11 and day.day in (3, 10, 17, 24) and slot == 2:
                field, customer, scenario = "F5A", "customer02", "RECURRING"
            elif day == date(2026, 11, 12) and slot == 2:
                customer, scenario = "customer01", "RESCHEDULED"
            elif day == date(2026, 11, 13) and slot == 2:
                customer, scenario, end = "customer03", "EXTENDED", start + 90
            elif i % 23 == 0:
                customer = "customer04"
                scenario = "CANCEL_FEE" if i % 46 == 0 else "CANCEL_FREE"
            elif i % 37 == 0:
                scenario = "NO_SHOW"
            code = f"S04-{day:%Y%m%d}-{slot + 1:02}"
            if not future and scenario == "COMPLETE" and i % 19 == 2:
                scenario = "MULTIPAY"
            service = ("BALL", "BIB", "WATER", "REFEREE")[(i // 4) % 4] if i % 4 == 1 else None
            promo = "ANPHU50" if customer is None and i % 17 == 0 and not future else None
            phone = f"0991{len(result) + 1:06}"
            ids = tuple(stable_id(f"{kind}:{code}") for kind in
                        ("booking", "payment1", "payment2", "refund", "line", "usage", "attempt1", "attempt2", "session", "charge", "reschedule", "occurrence"))
            values = (code, day.isoformat(), field, start, end, customer,
                      GUESTS[i % len(GUESTS)], phone, service, promo, scenario)
            result.append("(" + ",".join(str(v) if isinstance(v, int) else quote(v) for v in values + ids) + ")")
    return result


if __name__ == "__main__":
    sql = TARGET.read_text(encoding="utf-8")
    start, end = "-- BEGIN GENERATED PLAN", "-- END GENERATED PLAN"
    before, rest = sql.split(start, 1)
    _, after = rest.split(end, 1)
    plan = "\nINSERT INTO s04_plan (Code, BookingDate, FieldCode, StartMinute, EndMinute, CustomerKey, GuestName, GuestPhone, ServiceCode, PromoCode, Scenario, BookingId, Payment1Id, Payment2Id, RefundId, LineId, UsageId, Attempt1Id, Attempt2Id, SessionId, ChargeId, RescheduleId, OccurrenceId) VALUES\n"
    TARGET.write_text(before + start + plan + ",\n".join(rows()) + ";\n" + end + after, encoding="utf-8")
