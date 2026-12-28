"""Read-only aggregate verification of the isolated S04 demo databases."""
import csv
import json
import os
import subprocess
from collections import defaultdict
from pathlib import Path

HOST = os.environ["S04_MYSQL_HOST"]
if HOST not in ("localhost", "127.0.0.1"):
    raise SystemExit("Chỉ kiểm tra MySQL cục bộ.")
OUT = Path(os.environ["S04_AUDIT_OUTPUT"])
DBS = ("football_booking_s04_demo_b2", "football_booking_s04_demo_fresh5")
env = os.environ.copy()
env["MYSQL_PWD"] = env["S04_MYSQL_PASSWORD"]


def query(db, sql):
    if db not in DBS:
        raise ValueError("Database is outside the audit scope")
    args = [env["S04_MYSQL_EXE"], "--protocol=TCP", "--default-character-set=utf8mb4",
            "--host=" + HOST, "--port=" + env["S04_MYSQL_PORT"], "--user=" + env["S04_MYSQL_USER"],
            "--database=" + db, "--batch", "--raw", "--skip-column-names", "--execute=" + sql]
    result = subprocess.run(args, env=env, capture_output=True, encoding="utf-8")
    if result.returncode:
        raise RuntimeError("Truy vấn kiểm tra thất bại: " + result.stderr.splitlines()[0].split(" at line")[0])
    return result.stdout.splitlines()


def objects(db, sql):
    return [json.loads(line) for line in query(db, sql)]


def count(db, sql):
    return int(query(db, sql)[0])


def write_csv(name, rows):
    if not rows:
        raise RuntimeError("Empty evidence: " + name)
    with (OUT / name).open("w", encoding="utf-8-sig", newline="") as file:
        writer = csv.DictWriter(file, fieldnames=rows[0].keys())
        writer.writeheader()
        writer.writerows(rows)


SYN = "b.Note LIKE 'S04-DEMO-v1|%'"
checks, inventory, revenue, breakdown, cases = [], [], [], [], []
for db in DBS:
    for table in ("Fields", "FieldZones", "PricingRules", "PromoCodes", "Services"):
        n = count(db, f"SELECT COUNT(*) FROM {table}")
        inventory.append(dict(Database=db, Entity=table, Before=n, After=n, Basis="Catalog unchanged by S04"))
    for table in ("Bookings", "Payments", "PaymentAttempts", "BookingServices"):
        join = "" if table == "Bookings" else " t JOIN Bookings b ON b.Id=t.BookingId"
        total = count(db, f"SELECT COUNT(*) FROM {table}" + (" b" if not join else join))
        added = count(db, f"SELECT COUNT(*) FROM {table}" + (" b" if not join else join) + f" WHERE {SYN}")
        inventory.append(dict(Database=db, Entity=table, Before=total-added, After=total,
                              Basis="Non-S04 rows plus S04 rows"))
    refunds = count(db, "SELECT COUNT(*) FROM Payments WHERE PaymentType=2")
    demo_refunds = count(db, f"SELECT COUNT(*) FROM Payments t JOIN Bookings b ON b.Id=t.BookingId WHERE t.PaymentType=2 AND {SYN}")
    inventory.append(dict(Database=db, Entity="Refunds (payment type 2)", Before=refunds-demo_refunds,
                          After=refunds, Basis="Refund entries in Payments"))
    for role in ("Customer", "Staff"):
        total = count(db, f"SELECT COUNT(*) FROM AspNetUserRoles ur JOIN AspNetRoles r ON r.Id=ur.RoleId WHERE r.Name='{role}'")
        added = count(db, f"""SELECT COUNT(*) FROM AspNetUserRoles ur JOIN AspNetRoles r ON r.Id=ur.RoleId
            JOIN AspNetUsers u ON u.Id=ur.UserId WHERE r.Name='{role}' AND u.Email LIKE 's04.%@example.com' AND u.Email <> 's04.owner@example.com'""")
        inventory.append(dict(Database=db, Entity=role, Before=total-added, After=total,
                              Basis="Role memberships; S04 manifest separated"))

    predicates = {
        "booking count 300": f"SELECT ABS(COUNT(*)-300) FROM Bookings b WHERE {SYN}",
        "duplicate booking codes": f"""SELECT COUNT(*) FROM (SELECT BookingCode FROM Bookings b
            WHERE {SYN} GROUP BY BookingCode HAVING COUNT(*)>1) x""",
        "historical pending": f"SELECT COUNT(*) FROM Bookings b WHERE {SYN} AND BookingDate<'2026-12-29' AND Status=1",
        "pending outside window": f"SELECT COUNT(*) FROM Bookings b WHERE {SYN} AND Status=1 AND BookingDate NOT BETWEEN '2026-12-29' AND '2027-01-05'",
        "invalid times": f"""SELECT COUNT(*) FROM Bookings b WHERE {SYN} AND
            (StartMinute<0 OR EndMinute>1440 OR StartMinute>=EndMinute)""",
        "operating hours mismatch": f"""SELECT COUNT(*) FROM Bookings b JOIN Fields f ON f.Id=b.FieldId
            LEFT JOIN FieldOperatingHours h ON h.FieldId=f.Id AND h.DayOfWeek=DAYOFWEEK(b.BookingDate)-1
            WHERE {SYN} AND (h.Id IS NULL OR h.IsClosed=1 OR b.StartMinute<h.OpenMinute OR b.EndMinute>h.CloseMinute
            OR b.EndMinute-b.StartMinute<f.MinimumBookingMinutes OR MOD(b.StartMinute,f.SlotStepMinutes)<>0 OR MOD(b.EndMinute,f.SlotStepMinutes)<>0)""",
        "same-field overlapping reservations": f"""SELECT COUNT(*) FROM Bookings b JOIN Bookings x ON b.FieldId=x.FieldId
            AND b.BookingDate=x.BookingDate AND b.Id<>x.Id AND b.StartMinute<x.EndMinute AND b.EndMinute>x.StartMinute
            WHERE {SYN} AND b.Status IN (1,2,3,4,5) AND x.Status IN (1,2,3,4,5)""",
        "payment ledger mismatch": f"""SELECT COUNT(*) FROM Bookings b LEFT JOIN
            (SELECT BookingId,SUM(IF(PaymentType=1 AND Status=2,Amount,0)) Paid,
            SUM(IF(PaymentType=2 AND Status=2,Amount,0)) Refunded FROM Payments GROUP BY BookingId) p ON p.BookingId=b.Id
            WHERE {SYN} AND (b.PaidAmount<>COALESCE(p.Paid,0) OR b.RefundedAmount<>COALESCE(p.Refunded,0))""",
        "service snapshot mismatch": f"""SELECT COUNT(*) FROM Bookings b LEFT JOIN
            (SELECT BookingId,SUM(LineTotal) Amount FROM BookingServices GROUP BY BookingId) s ON s.BookingId=b.Id
            WHERE {SYN} AND b.ServiceAmount<>COALESCE(s.Amount,0)""",
        "booking total mismatch": f"""SELECT COUNT(*) FROM Bookings b LEFT JOIN
            (SELECT BookingId,SUM(Amount) Amount FROM BookingExtraCharges GROUP BY BookingId) e ON e.BookingId=b.Id
            WHERE {SYN} AND b.TotalAmount<>b.CourtAmount+b.ServiceAmount-b.DiscountAmount+b.CancellationFeeAmount+COALESCE(e.Amount,0)""",
        "invalid cancellation or refund": f"""SELECT COUNT(*) FROM Bookings b WHERE {SYN} AND
            (b.RefundedAmount>b.PaidAmount OR b.RefundedAmount<0 OR
             (b.Status=6 AND (b.CancelledAtUtc IS NULL OR b.UpdatedAtUtc<b.CancelledAtUtc)))""",
        "invalid timestamp order": f"SELECT COUNT(*) FROM Bookings b WHERE {SYN} AND b.UpdatedAtUtc<b.CreatedAtUtc",
        "payment timestamp before booking": f"""SELECT COUNT(*) FROM Payments p JOIN Bookings b ON b.Id=p.BookingId
            WHERE {SYN} AND (p.CreatedAtUtc<b.CreatedAtUtc OR p.ProcessedAtUtc<p.CreatedAtUtc)""",
        "invalid promotion snapshot": f"""SELECT COUNT(*) FROM Bookings b LEFT JOIN PromoCodes p ON p.Id=b.PromoCodeId
            WHERE {SYN} AND b.PromoCodeId IS NOT NULL AND (p.Id IS NULL OR b.PromoCodeSnapshot<>p.Code
            OR b.CreatedAtUtc<p.StartsAtUtc OR b.CreatedAtUtc>p.EndsAtUtc)""",
    }
    for label, sql in predicates.items():
        errors = count(db, sql)
        checks.append(dict(Database=db, Check=label, Violations=errors, Result="PASS" if errors == 0 else "FAIL"))

    # Verify each declared foreign key, including composite keys, with read-only anti-joins.
    keys = objects(db, """SELECT JSON_OBJECT('table',TABLE_NAME,'key',CONSTRAINT_NAME,'column',COLUMN_NAME,
        'parent',REFERENCED_TABLE_NAME,'parentColumn',REFERENCED_COLUMN_NAME) FROM information_schema.KEY_COLUMN_USAGE
        WHERE TABLE_SCHEMA=DATABASE() AND REFERENCED_TABLE_NAME IS NOT NULL ORDER BY TABLE_NAME,CONSTRAINT_NAME,ORDINAL_POSITION""")
    groups = defaultdict(list)
    for key in keys:
        groups[(key["table"], key["key"], key["parent"])].append(key)
    for (table, key, parent), columns in groups.items():
        on = " AND ".join(f"c.`{c['column']}`=p.`{c['parentColumn']}`" for c in columns)
        notnull = " AND ".join(f"c.`{c['column']}` IS NOT NULL" for c in columns)
        errors = count(db, f"SELECT COUNT(*) FROM `{table}` c LEFT JOIN `{parent}` p ON {on} WHERE {notnull} AND p.`{columns[0]['parentColumn']}` IS NULL")
        checks.append(dict(Database=db, Check="FK " + key, Violations=errors, Result="PASS" if errors == 0 else "FAIL"))

    monthly = objects(db, f"""SELECT JSON_OBJECT('Period',Period,'Bookings',N,'Gross',Gross,'Collected',Collected,
        'Refunds',Refunds,'Fees',Fees,'Outstanding',Outstanding,'NetLedger',NetLedger,'PreviousReportNet',PreviousReportNet)
        FROM (SELECT DATE_FORMAT(BookingDate,'%Y-%m') Period,COUNT(*) N,SUM(TotalAmount) Gross,SUM(PaidAmount) Collected,
        SUM(RefundedAmount) Refunds,SUM(CancellationFeeAmount) Fees,
        SUM(IF(Status IN (1,2,3,4,5),GREATEST(0,TotalAmount-PaidAmount+RefundedAmount),0)) Outstanding,
        SUM(PaidAmount-RefundedAmount) NetLedger,
        SUM(IF(Status IN (1,2,3,4,5) OR (Status=6 AND CancellationFeeAmount>0),GREATEST(0,PaidAmount-RefundedAmount),0)) PreviousReportNet
        FROM Bookings b WHERE {SYN} GROUP BY DATE_FORMAT(BookingDate,'%Y-%m')) x ORDER BY Period""")
    for row in monthly:
        revenue.append(dict(Database=db, **row))
    for dimension, expression in (("Day", "b.BookingDate"), ("Week", "YEARWEEK(b.BookingDate,3)"),
                                  ("Field", "f.Code")):
        rows = objects(db, f"""SELECT JSON_OBJECT('Bucket',Bucket,'Bookings',N,
            'Gross',Gross,'Collected',Collected,'Refunds',Refunds,'Fees',Fees,'Net',Net)
            FROM (SELECT CAST({expression} AS CHAR) Bucket,COUNT(*) N,SUM(b.TotalAmount) Gross,
            SUM(b.PaidAmount) Collected,SUM(b.RefundedAmount) Refunds,SUM(b.CancellationFeeAmount) Fees,
            SUM(b.PaidAmount-b.RefundedAmount) Net
            FROM Bookings b JOIN Fields f ON f.Id=b.FieldId WHERE {SYN}
            GROUP BY Bucket) x ORDER BY Bucket""")
        for row in rows:
            breakdown.append(dict(Database=db, Dimension=dimension, **row))
    if db == DBS[0]:
        conditions = {
            "Hoàn thành": "b.Status=5", "Xác nhận": "b.Status=2", "Chờ thanh toán": "b.Status=1",
            "Hủy có phí": "b.Status=6 AND b.CancellationFeeAmount>0",
            "Hủy không phí": "b.Status=6 AND b.CancellationFeeAmount=0", "Không đến": "b.Status=7",
            "Đặt đơn": "SUBSTRING_INDEX(b.Note,'|',-1)='COMPLETE'",
            "Định kỳ": "EXISTS(SELECT 1 FROM RecurringBookingOccurrences o WHERE o.BookingId=b.Id)",
            "Đổi lịch": "EXISTS(SELECT 1 FROM BookingRescheduleHistory h WHERE h.BookingId=b.Id)",
            "Gia hạn": "EXISTS(SELECT 1 FROM BookingExtraCharges c WHERE c.BookingId=b.Id)",
            "Tài khoản khách": "b.CustomerUserId IS NOT NULL", "Khách vãng lai": "b.CustomerUserId IS NULL",
            "Đặt cọc": "b.Status=2 AND b.PaidAmount>0 AND b.PaidAmount<b.TotalAmount",
            "Thanh toán đủ": "b.PaymentStatus=3", "Nhiều khoản thu": "SUBSTRING_INDEX(b.Note,'|',-1)='MULTIPAY'",
            "Thử lỗi rồi thành công": "EXISTS(SELECT 1 FROM PaymentAttempts a WHERE a.BookingId=b.Id AND a.Status=3) AND EXISTS(SELECT 1 FROM PaymentAttempts a WHERE a.BookingId=b.Id AND a.Status=2)",
            "Hoàn một phần": "b.RefundedAmount>0 AND b.RefundedAmount<b.PaidAmount",
            "Hoàn toàn bộ": "b.PaidAmount>0 AND b.RefundedAmount=b.PaidAmount",
            "Có dịch vụ": "b.ServiceAmount>0", "Không dịch vụ": "b.ServiceAmount=0",
            "Có khuyến mãi hợp lệ": "b.PromoCodeId IS NOT NULL",
            "Giờ ngày thường": "DAYOFWEEK(b.BookingDate) BETWEEN 2 AND 6 AND b.StartMinute<1080",
            "Giờ cao điểm tối": "DAYOFWEEK(b.BookingDate) BETWEEN 2 AND 6 AND b.StartMinute>=1080",
            "Cuối tuần": "DAYOFWEEK(b.BookingDate) IN (1,7)",
        }
        for label, predicate in conditions.items():
            n, example = query(db, f"SELECT COUNT(*),COALESCE(MIN(b.BookingCode),'') FROM Bookings b WHERE {SYN} AND ({predicate})")[0].split("\t")
            cases.append(dict(Scenario=label, Count=int(n), ExampleCode=example))
        for row in objects(db, f"""SELECT JSON_OBJECT('Scenario',f.Code,'Count',COUNT(*),'ExampleCode',MIN(b.BookingCode))
            FROM Bookings b JOIN Fields f ON f.Id=b.FieldId WHERE {SYN} GROUP BY f.Code"""):
            cases.append(row)

write_csv("DATABASE_INTEGRITY.csv", checks)
write_csv("logs/database-inventory.csv", inventory)
write_csv("REVENUE_RECONCILIATION.csv", revenue)
write_csv("logs/revenue-breakdown.csv", breakdown)
write_csv("DEMO_CASE_MATRIX.csv", cases)
print(f"Read-only checks: {len(checks)}, failures: {sum(r['Result']=='FAIL' for r in checks)}")
