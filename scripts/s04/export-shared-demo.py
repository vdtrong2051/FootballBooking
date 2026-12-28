"""Append only S04 synthetic rows from the local, validated demo B to the shared SQL.

Connection details are supplied to the process through S04_MYSQL_* variables.
No Identity hashes, real users, or arbitrary database rows are exported.
"""
import hashlib
import json
import os
import subprocess
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / "db" / "football_booking.sql"
MARKER = "-- BEGIN S04 DEMO SNAPSHOT"


def stable_id(key):
    return str(uuid.UUID(hex=hashlib.sha256(f"footballbooking:s04-v1:{key}".encode()).hexdigest()[:32]))


def literal(value):
    if value is None:
        return "NULL"
    if isinstance(value, (int, float)):
        return str(value)
    return "'" + str(value).replace("\\", "\\\\").replace("'", "''").replace("\n", "\\n").replace("\r", "\\r") + "'"


def query(sql):
    env = os.environ.copy()
    env["MYSQL_PWD"] = env["S04_MYSQL_PASSWORD"]
    args = [env["S04_MYSQL_EXE"], "--protocol=TCP", "--default-character-set=utf8mb4",
            "--host=" + env["S04_MYSQL_HOST"], "--port=" + env["S04_MYSQL_PORT"],
            "--user=" + env["S04_MYSQL_USER"], "--database=football_booking_s04_demo_b2",
            "--batch", "--raw", "--skip-column-names", "--execute=" + sql]
    result = subprocess.run(args, env=env, capture_output=True, encoding="utf-8", check=False)
    if result.returncode:
        raise RuntimeError("Không thể đọc bản chụp demo cục bộ.")
    return result.stdout.splitlines()


def table_rows(table, join, predicate):
    columns = query("SELECT COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() "
                    f"AND TABLE_NAME='{table}' ORDER BY ORDINAL_POSITION")
    if not columns:
        raise RuntimeError("Thiếu bảng trong bản chụp.")
    pairs = ",".join(f"'{column}',t.`{column}`" for column in columns)
    rows = [json.loads(line) for line in query(f"SELECT JSON_OBJECT({pairs}) FROM `{table}` t {join} WHERE {predicate} ORDER BY t.Id")]
    return columns, rows


def insert(table, columns, rows):
    if not rows:
        return ""
    values = ["(" + ",".join(literal(row.get(c)) for c in columns) + ")" for row in rows]
    return f"INSERT INTO `{table}` (" + ",".join(f"`{c}`" for c in columns) + ") VALUES\n" + ",\n".join(values) + ";\n"


def main():
    if os.environ.get("S04_MYSQL_HOST") not in ("localhost", "127.0.0.1") or os.environ.get("S04_EXPORT_CONFIRMED") != "1":
        raise SystemExit("Chỉ xuất từ DB demo B cục bộ đã xác nhận.")
    source = TARGET.read_text(encoding="utf-8").split(MARKER, 1)[0].rstrip() + "\n"
    if len(query("SELECT Id FROM Bookings WHERE BookingCode LIKE 'S04-%' AND Note LIKE 'S04-DEMO-v1|%'")) != 300:
        raise SystemExit("Bản chụp không đủ 300 booking S04.")
    accounts = [
        ("customer01", "Nguyễn Minh Tuấn", "0990000101"), ("customer02", "Trần Quốc Huy", "0990000102"),
        ("customer03", "Lê Hoàng Nam", "0990000103"), ("customer04", "Phạm Ngọc Ánh", "0990000104"),
        ("customer05", "Đặng Minh Khang", "0990000105"), ("staff01", "Lê Thu Hà", None), ("staff02", "Võ Quốc Bảo", None)]
    columns = ["Id", "FullName", "AccountStatus", "BaseSalary", "HourlyRate", "StandardHoursPerMonth",
               "CommissionPercent", "CreatedAtUtc", "UpdatedAtUtc", "UserName", "NormalizedUserName", "Email",
               "NormalizedEmail", "EmailConfirmed", "PasswordHash", "SecurityStamp", "ConcurrencyStamp",
               "PhoneNumber", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount"]
    users = []
    for key, name, phone in accounts:
        email = f"s04.{key}@example.com"
        values = [stable_id("user:" + key), name, 3, 0, 0, 160, 0, "2026-10-01 00:00:00",
                  "2026-10-01 00:00:00", email, email.upper(), email, email.upper(), 0, None, None, None,
                  phone, 0, 0, 1, 0]
        users.append(dict(zip(columns, values)))
    parts = ["\n" + MARKER + "\n",
             "-- Identity placeholders have no passwords or roles. Activate with --s04-provision-demo.\n",
             "SET @s04_install_utc = UTC_TIMESTAMP();\nSTART TRANSACTION;\n", insert("AspNetUsers", columns, users)]
    predicate = "b.BookingCode LIKE 'S04-%' AND b.Note LIKE 'S04-DEMO-v1|%'"
    specs = [
        ("Bookings", "", "t.BookingCode LIKE 'S04-%' AND t.Note LIKE 'S04-DEMO-v1|%'"),
        ("BookingServices", "JOIN Bookings b ON b.Id=t.BookingId", predicate),
        ("PromoCodeUsages", "JOIN Bookings b ON b.Id=t.BookingId", predicate),
        ("Payments", "JOIN Bookings b ON b.Id=t.BookingId", predicate),
        ("PaymentAttempts", "JOIN Bookings b ON b.Id=t.BookingId", predicate),
        ("BookingSessions", "JOIN Bookings b ON b.Id=t.BookingId", predicate),
        ("BookingExtraCharges", "JOIN Bookings b ON b.Id=t.BookingId", predicate),
        ("BookingRescheduleHistory", "JOIN Bookings b ON b.Id=t.BookingId", predicate),
        ("RecurringBookingSeries", "", f"t.Id='{stable_id('series:customer02-nov')}'"),
        ("RecurringBookingOccurrences", "JOIN Bookings b ON b.Id=t.BookingId", predicate)]
    for table, join, where in specs:
        cols, rows = table_rows(table, join, where)
        # Install-time timestamps keep future holds valid for the normal ten-minute window.
        future_ids = set(query("SELECT Id FROM Bookings WHERE BookingCode LIKE 'S04-%' AND BookingDate >= '2026-12-29'"))
        values = []
        for row in rows:
            future = (row.get("Id") in future_ids if table == "Bookings" else row.get("BookingId") in future_ids)
            parts_row = []
            for col in cols:
                if future and col in ("CreatedAtUtc", "UpdatedAtUtc", "ProcessedAtUtc") and row[col] is not None:
                    parts_row.append("@s04_install_utc")
                elif future and col == "ExpiresAtUtc" and row[col] is not None:
                    parts_row.append("@s04_install_utc + INTERVAL 10 MINUTE")
                else:
                    parts_row.append(literal(row.get(col)))
            values.append("(" + ",".join(parts_row) + ")")
        if values:
            parts.append(f"INSERT INTO `{table}` (" + ",".join(f"`{c}`" for c in cols) + ") VALUES\n" + ",\n".join(values) + ";\n")
    parts.extend(["COMMIT;\n", "-- END S04 DEMO SNAPSHOT\n"])
    guard = ("-- Fresh demo installation only. Select an empty database before importing.\n"
             "CREATE TEMPORARY TABLE s04_shared_guard (Ok int NOT NULL CHECK (Ok = 1));\n"
             "INSERT INTO s04_shared_guard SELECT COALESCE("
             "DATABASE() REGEXP '^football_booking_[a-z0-9_]*demo[a-z0-9_]*$' AND "
             "(SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE()) = 0 AND "
             "UTC_TIMESTAMP() >= '2026-12-28 05:00:00' AND UTC_TIMESTAMP() < '2026-12-29 11:00:00', 0);\n"
             "DROP TEMPORARY TABLE s04_shared_guard;\n")
    if "-- Fresh demo installation only." not in source:
        source = source.replace("SET NAMES utf8mb4;\n", "SET NAMES utf8mb4;\n" + guard, 1)
    TARGET.write_text(source + "\n".join(parts), encoding="utf-8")
    print("Shared demo snapshot updated: 300 bookings; no passwords exported.")


if __name__ == "__main__":
    main()
