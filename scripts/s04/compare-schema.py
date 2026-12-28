"""Compare two explicitly named local S04 schemas without reading business data."""
import os
import subprocess


def query(sql):
    host = os.environ["S04_MYSQL_HOST"]
    if host not in ("localhost", "127.0.0.1"):
        raise SystemExit("Chỉ kiểm tra MySQL cục bộ.")
    env = os.environ.copy()
    env["MYSQL_PWD"] = env["S04_MYSQL_PASSWORD"]
    command = [env["S04_MYSQL_EXE"], "--protocol=TCP", "--default-character-set=utf8mb4",
               "--host=" + host, "--port=" + env["S04_MYSQL_PORT"],
               "--user=" + env["S04_MYSQL_USER"], "--batch", "--raw", "--skip-column-names",
               "--execute=" + sql]
    result = subprocess.run(command, env=env, capture_output=True, encoding="utf-8")
    if result.returncode:
        raise RuntimeError("Không đọc được metadata MySQL cục bộ.")
    return result.stdout.splitlines()


shared = os.environ.get("S04_SCHEMA_DATABASE", "football_booking_s04_demo_fresh3")
if shared not in ("football_booking_s04_demo_fresh3", "football_booking_s04_demo_fresh4"):
    raise SystemExit("Unsafe schema comparison target.")
schemas = (shared, "football_booking_s04_demo_schema2")
queries = {
    "columns": """SELECT CONCAT(TABLE_NAME,'.',COLUMN_NAME,':',COLUMN_TYPE,':',IS_NULLABLE,
        ':',COALESCE(COLUMN_DEFAULT,'<null>'),':',EXTRA) FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA='{db}' ORDER BY TABLE_NAME,ORDINAL_POSITION""",
    "indexes": """SELECT CONCAT(TABLE_NAME,'.',INDEX_NAME,':',NON_UNIQUE,':',SEQ_IN_INDEX,
        ':',COALESCE(COLUMN_NAME,'<null>')) FROM information_schema.STATISTICS
        WHERE TABLE_SCHEMA='{db}' ORDER BY TABLE_NAME,INDEX_NAME,SEQ_IN_INDEX""",
    "foreign_keys": """SELECT CONCAT(k.TABLE_NAME,'.',k.CONSTRAINT_NAME,':',k.COLUMN_NAME,'->',
        k.REFERENCED_TABLE_NAME,'.',k.REFERENCED_COLUMN_NAME,':',r.DELETE_RULE,':',r.UPDATE_RULE)
        FROM information_schema.KEY_COLUMN_USAGE k JOIN information_schema.REFERENTIAL_CONSTRAINTS r
        ON r.CONSTRAINT_SCHEMA=k.CONSTRAINT_SCHEMA AND r.CONSTRAINT_NAME=k.CONSTRAINT_NAME
        AND r.TABLE_NAME=k.TABLE_NAME WHERE k.TABLE_SCHEMA='{db}' AND k.REFERENCED_TABLE_NAME IS NOT NULL
        ORDER BY k.TABLE_NAME,k.CONSTRAINT_NAME,k.ORDINAL_POSITION""",
}
for name, sql in queries.items():
    left, right = (set(query(sql.format(db=db))) for db in schemas)
    print(f"{name}: shared={len(left)}, migrated={len(right)}, shared-only={len(left-right)}, migrated-only={len(right-left)}")
    for row in sorted(left - right):
        print("  shared-only", row)
    for row in sorted(right - left):
        print("  migrated-only", row)
    if left != right:
        raise SystemExit(1)
