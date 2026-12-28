"""Import the shared SQL into a new, explicitly named local demo database."""
import json
import os
from pathlib import Path
import re
import subprocess

host = os.environ["S04_MYSQL_HOST"]
database = os.environ["S04_IMPORT_DATABASE"]
if host not in ("localhost", "127.0.0.1") or not re.fullmatch(r"football_booking_s04_demo_fresh[0-9]+", database):
    raise SystemExit("Unsafe local import target.")
env = os.environ.copy()
env["MYSQL_PWD"] = env["S04_MYSQL_PASSWORD"]
base = [env["S04_MYSQL_EXE"], "--protocol=TCP", "--default-character-set=utf8mb4",
        "--host=" + host, "--port=" + env["S04_MYSQL_PORT"], "--user=" + env["S04_MYSQL_USER"],
        "--batch", "--skip-column-names"]


def run(args, data=None):
    result = subprocess.run(base + args, input=data, env=env, capture_output=True)
    if result.returncode:
        raise RuntimeError("MySQL import step failed. The isolated database is left in place for inspection.")
    return result.stdout.decode("utf-8").strip()


if run(["--execute=SELECT COUNT(*) FROM information_schema.SCHEMATA WHERE SCHEMA_NAME='" + database + "'"]) != "0":
    raise SystemExit("Target already exists; no changes made.")
run(["--execute=CREATE DATABASE `" + database + "` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci"])
run(["--database=" + database], Path("db/football_booking.sql").read_bytes())
counts = run(["--database=" + database, "--execute=SELECT "
              "(SELECT COUNT(*) FROM `__EFMigrationsHistory`),"
              "(SELECT COUNT(*) FROM Bookings WHERE Note LIKE 'S04-DEMO-v1|%'),"
              "(SELECT COUNT(*) FROM AspNetUsers WHERE Email LIKE 's04.%@example.com')"])
migrations, bookings, identities = map(int, counts.split("\t"))
result = dict(database=database, migrations=migrations, syntheticBookings=bookings,
              identityPlaceholders=identities, passed=migrations == 5 and bookings == 300 and identities == 7)
output = Path(os.environ["S04_AUDIT_OUTPUT"]) / "logs" / "fresh-import.json"
output.write_text(json.dumps(result, indent=2), encoding="utf-8")
print("Fresh SQL import:", "PASS" if result["passed"] else "FAIL")
if not result["passed"]:
    raise SystemExit(1)
