"""Replace contact details in the legacy SQL snapshot with synthetic values.

Only the 20 original Bookings rows in the shared file are changed. This never
connects to MySQL and does not change any operational database.
"""
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]
SQL = ROOT / "db" / "football_booking.sql"
MARKER = "-- BEGIN S04 DEMO SNAPSHOT"
NAMES = (
    "Nguyễn Minh Tuấn", "Trần Quốc Huy", "Lê Hoàng Nam", "Phạm Ngọc Ánh",
    "Đặng Minh Khang", "Võ Thu Hà", "Bùi Quốc Bảo", "Phan Gia Hân",
    "Hoàng Minh Đức", "Đỗ Thanh Tâm", "Ngô Quang Vinh", "Đinh Hải Yến",
    "Lý Anh Dũng", "Mai Thảo Vy", "Trương Đức Long", "Hồ Ngọc Mai",
    "Huỳnh Gia Phúc", "Vũ Bảo Trâm", "Tạ Quốc Việt", "Dương Minh Châu",
)


def split_values(value):
    """Split SQL values at top-level commas, respecting MySQL string escapes."""
    parts, start, depth, quoted, i = [], 0, 0, False, 0
    while i < len(value):
        c = value[i]
        if quoted:
            if c == "\\":
                i += 2
                continue
            if c == "'":
                if i + 1 < len(value) and value[i + 1] == "'":
                    i += 2
                    continue
                quoted = False
        elif c == "'":
            quoted = True
        elif c == "(":
            depth += 1
        elif c == ")":
            depth -= 1
        elif c == "," and depth == 0:
            parts.append(value[start:i].strip())
            start = i + 1
        i += 1
    if quoted or depth != 0:
        raise ValueError("Unbalanced SQL values.")
    parts.append(value[start:].strip())
    return parts


def literal(value):
    return "'" + value.replace("'", "''") + "'"


def main():
    sql = SQL.read_text(encoding="utf-8")
    base, separator, snapshot = sql.partition(MARKER)
    if not separator:
        raise SystemExit("Missing S04 snapshot marker.")
    pattern = re.compile(r"^INSERT INTO `Bookings` \(([^\n]+)\) VALUES (.+);$", re.MULTILINE)
    matches = list(pattern.finditer(base))
    if len(matches) != 1:
        raise SystemExit("Expected exactly one legacy booking statement.")
    match = matches[0]
    columns = [x.strip().strip("`") for x in split_values(match.group(1))]
    indexes = {key: columns.index(key) for key in
               ("CustomerName", "CustomerPhone", "CustomerPhoneNormalized", "CustomerEmail")}
    rows = []
    for item in split_values(match.group(2)):
        if not item.startswith("(") or not item.endswith(")"):
            raise SystemExit("Invalid legacy booking tuple.")
        fields = split_values(item[1:-1])
        if len(fields) != len(columns):
            raise SystemExit("Unexpected legacy booking columns.")
        rows.append(fields)
    if len(rows) != len(NAMES):
        raise SystemExit("Unexpected legacy booking count; review manually.")
    phones = sorted({row[indexes["CustomerPhoneNormalized"]] for row in rows})
    if len(phones) != len(NAMES):
        raise SystemExit("Unexpected duplicate legacy contact; review manually.")
    mapping = {phone: index for index, phone in enumerate(phones, 1)}
    for row in rows:
        index = mapping[row[indexes["CustomerPhoneNormalized"]]]
        phone = f"09900002{index:02d}"
        for key, value in (("CustomerName", NAMES[index - 1]), ("CustomerPhone", phone),
                           ("CustomerPhoneNormalized", phone),
                           ("CustomerEmail", f"s04.baseline{index:02d}@example.com")):
            row[indexes[key]] = literal(value)
    replacement = "INSERT INTO `Bookings` (" + match.group(1) + ") VALUES " + ",".join(
        "(" + ",".join(row) + ")" for row in rows) + ";"
    SQL.write_text(base[:match.start()] + replacement + base[match.end():] + separator + snapshot,
                   encoding="utf-8")
    print("Shared baseline contact details sanitized: 20 bookings.")


if __name__ == "__main__":
    main()
