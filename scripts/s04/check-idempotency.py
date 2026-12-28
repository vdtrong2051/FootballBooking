"""Run the additive seed twice on the isolated local S04 B database."""
import json
import os
import subprocess
from pathlib import Path

env = os.environ.copy()
if env["S04_MYSQL_HOST"] not in ("localhost", "127.0.0.1"):
    raise SystemExit("Chỉ dùng MySQL cục bộ.")
env["MYSQL_PWD"] = env["S04_MYSQL_PASSWORD"]
db = "football_booking_s04_demo_b2"
base = [env["S04_MYSQL_EXE"], "--protocol=TCP", "--default-character-set=utf8mb4",
        "--host=" + env["S04_MYSQL_HOST"], "--port=" + env["S04_MYSQL_PORT"],
        "--user=" + env["S04_MYSQL_USER"], "--database=" + db, "--batch"]


def snapshot():
    sql = """SELECT JSON_OBJECT('bookings',COUNT(*),'paid',SUM(PaidAmount),'refunds',SUM(RefundedAmount),
      'payments',(SELECT COUNT(*) FROM Payments p JOIN Bookings x ON x.Id=p.BookingId WHERE x.Note LIKE 'S04-DEMO-v1|%'),
      'attempts',(SELECT COUNT(*) FROM PaymentAttempts p JOIN Bookings x ON x.Id=p.BookingId WHERE x.Note LIKE 'S04-DEMO-v1|%'),
      'services',(SELECT COUNT(*) FROM BookingServices s JOIN Bookings x ON x.Id=s.BookingId WHERE x.Note LIKE 'S04-DEMO-v1|%'),
      'accounts',(SELECT COUNT(*) FROM AspNetUsers WHERE Email LIKE 's04.%@example.com'))
      FROM Bookings WHERE Note LIKE 'S04-DEMO-v1|%'"""
    r = subprocess.run(base + ["--skip-column-names", "--execute=" + sql], env=env, capture_output=True, encoding="utf-8")
    if r.returncode:
        raise RuntimeError("Không đọc được số liệu đối soát.")
    return json.loads(r.stdout)


def seed(expected):
    init = (f"SET @s04_demo_isolated=1,@s04_maintenance_window=1,@s04_expected_database='{expected}',"
            "@s04_late_cancellation_fee_percent=10")
    return subprocess.run(base + ["--init-command=" + init], input=Path("db/seed_demo_2026_11_12.sql").read_bytes(),
                          env=env, capture_output=True).returncode


before = snapshot()
first = seed(db)
after_first = snapshot()
second = seed(db)
after_second = snapshot()
rejected = seed("football_booking_s04_demo_wrong") != 0
after_rejection = snapshot()
result = dict(database=db, before=before, firstExit=first, afterFirst=after_first, secondExit=second,
              afterSecond=after_second, invalidTargetRejected=rejected, afterRejected=after_rejection,
              passed=first == second == 0 and before == after_first == after_second == after_rejection and rejected)
out = Path(os.environ["S04_AUDIT_OUTPUT"]) / "logs" / "seed-idempotency.json"
out.write_text(json.dumps(result, indent=2), encoding="utf-8")
print("Idempotency:", "PASS" if result["passed"] else "FAIL")
