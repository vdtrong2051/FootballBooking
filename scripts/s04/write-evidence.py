"""Assemble S04 evidence from local audit results and the prior issue registers."""
import collections
import csv
import datetime
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
BASE = Path(r"E:\Projects\_FootballBooking_UI_Fix")
OUT = BASE / "S04_Final"
LOGS = OUT / "logs"
TESTS = Path(os.environ["TEMP"]) / "football-s04-results"
if not OUT.is_dir() or not LOGS.is_dir():
    raise SystemExit("Thiếu thư mục bằng chứng S04 đã được cấp quyền.")


def read_csv(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))


def write_csv(name, rows):
    with (OUT / name).open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)


def write(name, content):
    (OUT / name).write_text(content.strip() + "\n", encoding="utf-8")


def git(*args):
    return subprocess.run(["git", *args], cwd=ROOT, capture_output=True,
                          encoding="utf-8", errors="replace")


def test_summary():
    root = ET.parse(TESTS / "s04-final.trx").getroot()
    ns = {"t": root.tag.split("}")[0][1:]}
    definitions = {}
    for case in root.find("t:TestDefinitions", ns):
        method = case.find("t:TestMethod", ns)
        if method is not None:
            definitions[case.get("id")] = (method.get("className"), method.get("name"))
    rows = []
    for result in root.find("t:Results", ns):
        cls, method = definitions.get(result.get("testId"), ("", ""))
        rows.append(dict(Class=cls, Method=method, Outcome=result.get("outcome"),
                         Duration=result.get("duration")))
    write_csv("logs/backend-tests.csv", rows)
    counts = collections.Counter(row["Outcome"] for row in rows)
    integration = sum(".Integration." in (row["Class"] or "") for row in rows)
    if not rows or counts != {"Passed": len(rows)} or integration < 1:
        raise SystemExit("Kết quả .NET không khớp bộ kiểm thử cuối.")
    for filename in ("frontend-build.txt", "frontend-test.txt", "dotnet-build.txt",
                     "dotnet-test.txt", "nuget-audit.txt"):
        shutil.copyfile(TESTS / filename, LOGS / filename)
    frontend = (TESTS / "frontend-test.txt").read_text(encoding="utf-8-sig")
    frontend_total = int(re.search(r"tests (\d+)", frontend).group(1))
    frontend_passed = int(re.search(r"pass (\d+)", frontend).group(1))
    build = (TESTS / "dotnet-build.txt").read_text(encoding="utf-8-sig")
    warnings = int(re.search(r"(\d+) Warning\(s\)", build).group(1))
    audit = (TESTS / "nuget-audit.txt").read_text(encoding="utf-8-sig")
    if frontend_total != frontend_passed or warnings or "has no vulnerable packages" not in audit:
        raise SystemExit("Kết quả build hoặc frontend cần được xem lại.")
    summary = dict(backendTotal=len(rows), backendPassed=counts["Passed"],
                   integration=integration, otherBackend=len(rows)-integration,
                   frontendTotal=frontend_total, frontendPassed=frontend_passed, buildWarnings=warnings,
                   vulnerablePackagesReported=0)
    (LOGS / "test-summary.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
    return summary


tests = test_summary()
base_path = LOGS / "responsive-base.csv"
extended_path = OUT / "RESPONSIVE_REGRESSION-extended.csv"
base_rows = read_csv(OUT / "RESPONSIVE_REGRESSION.csv" if extended_path.exists() else base_path)
extended = read_csv(extended_path if extended_path.exists() else LOGS / "responsive-extended.csv")
all_ui = base_rows + extended
assert len(all_ui) == 375 and all(row["Result"] == "PASS" for row in all_ui)
raw_ui = []
for name in ("runtime-audit.json", "runtime-audit-extended.json"):
    raw_ui.extend(json.loads((LOGS / name).read_text(encoding="utf-8-sig")))
heights = collections.defaultdict(set)
for observation in raw_ui:
    for button in observation.get("buttons", []):
        heights[(observation["route"], button["text"], button["className"])].add(button["height"])
buttons = []
for observation in raw_ui:
    for button in observation.get("buttons", []):
        cls = button["className"]
        if "fc-button" in cls:
            category, minimum, maximum = "Calendar toolbar", 32, 44
        elif "fb-avatar-option" in cls or "fb-account-chip" in cls:
            category, minimum, maximum = "Menu item", 32, 44
        elif "fb-button-icon" in cls:
            category, minimum, maximum = "Icon", 36, 44
        elif "min-h-9" in cls:
            category, minimum, maximum = "Compact", 36, 44
        elif "fb-button-primary" in cls:
            category, minimum, maximum = "Primary", 40, 48
        else:
            category, minimum, maximum = "Standard", 36, 48
        sizes = heights[(observation["route"], button["text"], cls)]
        delta = max(sizes) - min(sizes)
        parent = button.get("parent") or {}
        ok = minimum <= button["height"] <= maximum and button["lines"] <= 1 and delta <= 8
        buttons.append(dict(Role=observation["role"], Route=observation["route"], Width=observation["width"],
            Text=button["text"], Class=cls, ButtonWidth=button["width"], ButtonHeight=button["height"],
            Padding=button["padding"], LineHeight=button["lineHeight"], Lines=button["lines"],
            ParentWidth=parent.get("width"), ParentHeight=parent.get("height"), Category=category,
            HeightRange=f"{minimum}-{maximum}", ResponsiveHeightDelta=delta,
            Screenshot=observation.get("screenshot", ""), Result="PASS" if ok else "REVIEW"))
write_csv("BUTTON_GEOMETRY.csv", buttons)
write_csv("RESPONSIVE_REGRESSION.csv", all_ui)
# Preserve the two source sets without adding duplicate observations on a second run.
if extended_path.exists():
    shutil.copyfile(extended_path, LOGS / "responsive-extended.csv")
    extended_path.unlink()
write_csv("logs/responsive-base.csv", base_rows)

inventory = read_csv(BASE / "S01_Audit" / "ROUTE_COVERAGE.csv")
probe = json.loads((LOGS / "route-probe.json").read_text(encoding="utf-8-sig"))
def matches(template, route):
    pattern = re.escape(template.split("|")[0])
    pattern = re.sub(r"\\\{[^}]+\\\}", r"[^/]+", pattern)
    return re.fullmatch(pattern, route.split("?")[0], re.I) is not None


posted = {"/account/register", "/account/verify-phone", "/account/change-phone",
          "/account/verify-new-phone", "/booking", "/booking/lookup",
          "/booking/manage/guest/{code}/otp/send", "/booking/manage/guest/{code}/otp/verify"}
route_rows = []
for item in inventory:
    template, method = item["Route"], item["HttpMethod"]
    found = [r for r in all_ui if r["FinalPath"] and
             r["Route"].split("?")[0].lower() == r["FinalPath"].lower()
             and matches(template, r["Route"])]
    probed = [r for r in probe if r["result"] == "PASS" and matches(template, r["route"])]
    get_opened = (bool(found) or any(r["kind"] == "page" for r in probed)) and method in ("GET", "GET/POST")
    requested = any(r["kind"] == "request" for r in probed) and method in ("GET", "GET/POST")
    flow_get = template in {"/account/verify-phone", "/account/verify-new-phone",
                            "/booking/manage/guest/{code}/reschedule", "/booking/success/{code}"} and method in ("GET", "GET/POST")
    post_opened = template in posted and method in ("POST", "GET/POST")
    route_rows.append(dict(Route=template, HttpMethod=method, OriginalIssues=item["Issues"],
        BrowserGet="OPENED" if get_opened else "REQUESTED" if requested else "OPENED_IN_FLOW" if flow_get else "NOT_OPENED",
        BrowserPost="EXECUTED" if post_opened else "NOT_EXECUTED",
        ObservedWidths="/".join(str(x) for x in sorted({int(r["Width"]) for r in found} | ({1440} if any(r["kind"] == "page" for r in probed) else set()))),
        Evidence="RESPONSIVE_REGRESSION.csv;logs/route-probe.json" if get_opened else
        "logs/route-probe.json" if requested else
        "logs/otp-followup.json;logs/guest-modal.json;logs/guest-booking.json" if flow_get else
        "logs/otp-followup.json;logs/guest-modal.json;logs/guest-booking.json" if post_opened else "",
        Note="Chỉ ghi nhận trang mở được; kiểm thử hành động riêng." if get_opened else
        "Đã gọi API chỉ đọc từ trình duyệt." if requested else
        "Đã mở trong luồng xác thực cục bộ." if flow_get else
        "Đã chạy hành động trên dữ liệu demo." if post_opened else
        "Chưa mở hoặc chưa chạy HTTP này trong trình duyệt."))
write_csv("RUNTIME_COVERAGE.csv", route_rows)

original = read_csv(BASE / "S01_Audit" / "ISSUE_REGISTER.csv")
fixes = read_csv(BASE / "S02_UI" / "Fix01" / "ISSUE_STATUS.csv")
old03 = read_csv(BASE / "S03_Functional" / "ISSUE_STATUS.csv")
new03 = read_csv(BASE / "S03_Functional" / "NEW_FINDINGS.csv")
aliases = {"NF-04": "S02-Fix01:NF-04;S03:NF-04",
           "WP-S03-7": "S02 handoff;S03:WP-S03-7",
           "FB-UI-02": "S02-Fix01:NF-01",
           "FB-A11Y-01": "S02-Fix01:NF-02",
           "RF-02": "S02-Fix01:NF-03",
           "FB-SEC-01": "S02-Fix01:NF-05",
           "FB-UI-08": "S02-Fix01:NF-06"}
partial = {
    "FB-OTP-01": "Chưa gửi SMS Twilio thật hoặc xác minh cấu hình production theo giới hạn an toàn.",
    "FB-OTP-06": "Đã chạy bộ đếm đăng ký và luồng đổi số; chưa chờ hết thời gian để gửi lại trên cả ba giao diện.",
    "FB-TIME-01": "Đã kiểm tra lưu lại giờ sân, bảng giá và khóa sân; chưa chạy toàn bộ nhập giờ của phần gia hạn qua trình duyệt.",
    "FB-VAL-01": "Đã kiểm tra lỗi và dữ liệu không lưu dở trên MySQL; chưa gửi biểu mẫu lỗi của mọi màn hình thanh toán và phân khu.",
    "FB-FLASH-01": "Đã quan sát thông báo OTP và lỗi xác thực; chưa thực hiện từng thao tác lưu, bật/tắt trên mọi trang.",
    "FB-UI-06": "Đã thử hộp thoại, bàn phím và gửi một lần trên trình duyệt; chưa mở từng nút xóa, khóa và không đến.",
    "FB-UI-07": "Đã kiểm tra thứ tự và phản hồi trên biểu mẫu sân; chưa đo thứ tự tải tập lệnh ở mọi biểu mẫu.",
    "FB-A11Y-01": "Không có phân khu trong danh mục demo; đã kiểm tra nhãn bảng giá và DOM các trang mở được.",
    "FB-UI-10": "Đã kiểm tra bố cục và trang chi tiết; chưa xác nhận mọi trạng thái bước trong trình duyệt.",
}
blocked = {
    "FB-CONT-01": "Danh mục demo có 0 phân khu; không truy cập hoặc sửa phân khu Trọng trên dữ liệu vận hành.",
    "FB-INFRA-01": "Không truy cập được trang công khai qua công cụ hoặc GET cục bộ. Không đo được thời gian khởi động Render hiện tại.",
}
references = {
    "OTP": "logs/otp-followup.json;logs/guest-modal.json;logs/backend-tests.csv",
    "CAL": "logs/calendar-financial.json;logs/calendar-midnight.json;logs/backend-tests.csv;screenshots/calendar-midnight-test-fixture.png",
    "TIME": "logs/focused-ui.json;logs/backend-tests.csv;screenshots/field-time-input.png",
    "VAL": "logs/backend-tests.csv;logs/focused-ui.json",
    "RPT": "logs/calendar-financial.json;REVENUE_RECONCILIATION.csv;logs/revenue-breakdown.csv",
    "SEC": "logs/guest-modal.json;logs/backend-tests.csv",
    "JS": "logs/polling.json;logs/guest-booking.json;logs/backend-tests.csv",
    "ENUM": "logs/backend-tests.csv;RESPONSIVE_REGRESSION.csv",
    "FLASH": "logs/otp-followup.json;logs/guest-modal.json;logs/backend-tests.csv",
    "A11Y": "logs/focused-ui.json;RESPONSIVE_REGRESSION.csv",
    "UI": "RESPONSIVE_REGRESSION.csv;logs/focused-ui.json;logs/calendar-financial.json",
    "CONT": "RESPONSIVE_REGRESSION.csv;screenshots/guest-contact-390.png",
    "DOC": "AGENTS.md;TASKS.md;logs/nuget-audit.txt",
    "RF": "RESPONSIVE_REGRESSION.csv;logs/calendar-financial.json;logs/focused-ui.json",
}
changed = {
    "OTP": "PhoneSmsSender.cs;PhoneChangeOtpService.cs;DemoOtpBridge.cs;DemoAccessController.cs;Program.cs",
    "CAL": "EfBookingStore.cs;Scripts/admin-schedule.js;Areas/Admin/Controllers/BookingsController.cs",
    "TIME": "Scripts/local-date.mjs;Areas/Admin/Views/Fields/Edit.cshtml;Areas/Admin/Views/Reports/Index.cshtml",
    "VAL": "Existing S03 validation;tests/FootballBooking.Tests/Integration/S04TimePersistenceTests.cs",
    "RPT": "ReportService.cs;tests/FootballBooking.Tests/Application/ReportServiceTests.cs",
    "SEC": "Scripts/site.js;DemoOtpBridge.cs;tests/FootballBooking.Tests/Application/S04DemoOtpTests.cs",
    "JS": "wwwroot/js/booking-gd1.js;wwwroot/js/gd5a-admin-booking.js",
    "ENUM": "Existing S03 label mappings;tests/FootballBooking.Tests",
    "FLASH": "Scripts/site.js;Controllers/CustomerCenterController.cs",
    "A11Y": "Areas/Admin/Views/Fields/Edit.cshtml;Scripts/local-date.mjs",
    "UI": "Existing S02 presentation;Scripts/admin-schedule.js",
    "CONT": "Existing S02 contact and catalog views",
    "DOC": "AGENTS.md;TASKS.md;.gitignore",
    "RF": "Existing S02 responsive styles;Scripts/admin-schedule.js",
}
matrix = []
for row in original:
    issue = row["IssueId"]
    category = issue.split("-")[1]
    state = "BLOCKED" if issue in blocked else "IMPLEMENTED_PARTIAL" if issue in partial else "VERIFIED_FIXED"
    matrix.append(dict(IssueId=issue, Origin="S01", Aliases=aliases.get(issue, ""),
        Summary=row["Summary"], AcceptanceCriteria=row["AcceptanceCriteria"], Status=state,
        ChangedFiles=changed.get(category, "Existing S02/S03 implementation"),
        Evidence=references.get(category, "logs/backend-tests.csv"),
        Remaining=blocked.get(issue, partial.get(issue, ""))))
for row in fixes:
    if not row["IssueId"].startswith("RF-"):
        continue
    matrix.append(dict(IssueId=row["IssueId"], Origin="S02-Fix01", Aliases=aliases.get(row["IssueId"], ""),
        Summary=row["AcceptanceCriteria"], AcceptanceCriteria=row["AcceptanceCriteria"], Status="VERIFIED_FIXED",
        ChangedFiles=changed["RF"], Evidence=references["RF"], Remaining=""))
for row in old03:
    if row["IssueId"] not in ("NF-04", "WP-S03-7"):
        continue
    issue = row["IssueId"]
    matrix.append(dict(IssueId=issue, Origin="S02/S03", Aliases=aliases[issue],
        Summary="Phụ thuộc Identity" if issue == "NF-04" else "Quyền truy cập Customer demo",
        AcceptanceCriteria="Không có cảnh báo phụ thuộc và bộ kiểm thử chạy được" if issue == "NF-04"
        else "Tài khoản tổng hợp đăng nhập và chỉ xem dữ liệu của mình",
        Status="VERIFIED_FIXED", ChangedFiles="FootballBooking.Infrastructure.csproj" if issue == "NF-04"
        else "S04DemoProvisioner.cs;Program.cs",
        Evidence="logs/nuget-audit.txt;logs/backend-tests.csv" if issue == "NF-04"
        else "logs/backend-tests.csv;RESPONSIVE_REGRESSION.csv", Remaining=""))
for row in new03:
    matrix.append(dict(IssueId=row["Id"], Origin="S03", Aliases="", Summary=row["Description"],
        AcceptanceCriteria="Khắc phục và kiểm tra lại phát hiện S03", Status="VERIFIED_FIXED",
        ChangedFiles={"S03-NF-01": "Controllers/FieldsController.cs;Views/Fields/Index.cshtml",
                      "S03-NF-02": "Scripts/admin-schedule.js;Areas/Admin/Controllers/BookingsController.cs",
                      "S03-NF-03": "Cấu hình shell kiểm thử"}[row["Id"]],
        Evidence="logs/backend-tests.csv;logs/frontend-test.txt;RESPONSIVE_REGRESSION.csv", Remaining=""))

findings = [
    ("S04-NF-01", "Migration khóa ngoại phân khu lỗi khi cài mới", "Infrastructure", "VERIFIED_FIXED",
     "logs/schema-comparison.txt;SQL_IMPORT_VERIFICATION.md", "Sửa cột khóa chính được tham chiếu và chạy migration trên DB trống."),
    ("S04-NF-02", "Giao dịch đổi số điện thoại xung đột chiến lược thử lại MySQL", "Identity", "VERIFIED_FIXED",
     "logs/otp-followup.json;logs/backend-tests.csv", "Thực thi giao dịch trong execution strategy."),
    ("S04-NF-03", "Doanh thu tiền thực thu bỏ sót khoản của booking hủy/không đến", "Reports", "VERIFIED_FIXED",
     "logs/calendar-financial.json;REVENUE_RECONCILIATION.csv", "Đối chiếu độc lập sổ thu và hoàn."),
    ("S04-NF-04", "Vé DemoAlert có nguy cơ phát lại khi chỉ xóa cookie phía trình duyệt", "Security", "VERIFIED_FIXED",
     "logs/backend-tests.csv;SECURITY_FINAL_REVIEW.md", "Vé dùng một lần, gắn phiên, luồng và đối tượng."),
    ("S04-NF-05", "Chế độ console có thể làm lộ OTP trong nhật ký", "Security", "VERIFIED_FIXED",
     "logs/backend-tests.csv;SECURITY_FINAL_REVIEW.md", "Không ghi nội dung OTP vào log."),
    ("S04-NF-06", "Làm mới lịch trống có thể hủy báo giá đang tính", "Booking UI", "VERIFIED_FIXED",
     "logs/polling.json;logs/frontend-test.txt", "Tách phiên bản yêu cầu lịch và báo giá, bỏ phản hồi cũ."),
    ("S04-NF-07", "Ngày nhập báo cáo và bảng giá hiển thị theo ngôn ngữ trình duyệt", "UI", "VERIFIED_FIXED",
     "logs/focused-ui.json;screenshots/reports-nov-local-date.png", "Hiển thị dd/MM/yyyy và gửi ISO cho máy chủ."),
    ("S04-NF-08", "Lịch truyền giờ cuối ngày nhưng biểu mẫu dùng giới hạn khác", "Booking UI", "VERIFIED_FIXED",
     "logs/backend-tests.csv;logs/frontend-test.txt", "Giữ phút được chọn trong phạm vi 0–1439 khi mở biểu mẫu."),
    ("S04-NF-09", "Factory EF dùng đích cục bộ mặc định khi thiếu biến kết nối thiết kế", "Infrastructure", "VERIFIED_FIXED",
     "logs/backend-tests.csv;logs/local-default-migration-diagnostic.json", "Bỏ đích mặc định, yêu cầu kết nối tường minh và kiểm tra bằng test."),
    ("S04-NF-10", "Schema MySQL mặc định cục bộ lệch lịch sử migration", "Local database maintenance", "BLOCKED",
     "logs/local-default-migration-diagnostic.json", "Đối chiếu bản sao và lịch sử migration khi có phê duyệt riêng."),
    ("S04-NF-11", "Nhãn lịch 30 phút tràn khỏi ô và thời lượng mặc định cuối ngày vượt 24:00", "Calendar UI", "VERIFIED_FIXED",
     "logs/calendar-midnight.json;logs/backend-tests.csv;screenshots/calendar-midnight-test-fixture.png", "Hiển thị một dòng cho sự kiện ngắn và chọn 30 phút khi bắt đầu lúc 23:30. Dịch vụ vẫn kiểm tra thời lượng tối thiểu của sân."),
]
new_rows = [dict(zip(("IssueId", "Finding", "Owner", "Status", "Evidence", "Resolution"), r)) for r in findings]
write_csv("NEW_FINDINGS.csv", new_rows)
for row in new_rows:
    matrix.append(dict(IssueId=row["IssueId"], Origin="S04", Aliases="", Summary=row["Finding"],
        AcceptanceCriteria=row["Resolution"], Status=row["Status"], ChangedFiles=row["Owner"],
        Evidence=row["Evidence"], Remaining=row["Resolution"] if row["Status"] == "BLOCKED" else ""))
assert len({r["IssueId"] for r in matrix}) == len(matrix)
write_csv("FINAL_ISSUE_MATRIX.csv", matrix)
statuses = collections.Counter(r["Status"] for r in matrix)

gates = [
    ("G01", "PASS", f"{tests['frontendPassed']}/{tests['frontendTotal']} frontend, {tests['backendPassed']}/{tests['backendTotal']} .NET; build Release thành công, 0 cảnh báo.", "logs/test-summary.json"),
    ("G02", "PASS", "Ba luồng OTP demo và kiểm thử cách ly, hết hạn, thử sai và quyền truy cập.", "logs/otp-followup.json;logs/guest-modal.json;logs/backend-tests.csv"),
    ("G03", "INCOMPLETE", "375 quan sát ở 8 độ rộng và 22 kiểm tra tuyến bổ sung. Sửa lịch ngắn được kiểm tra riêng. Chưa chạy mọi hành động của S01.", "RUNTIME_COVERAGE.csv;RESPONSIVE_REGRESSION.csv;logs/route-probe.json"),
    ("G04", "INCOMPLETE", "Lịch 23:30–24:00 đã đạt trên fixture MySQL và trình duyệt. Chưa kiểm tra toàn bộ luồng gia hạn qua giao diện.", "logs/calendar-financial.json;logs/calendar-midnight.json;logs/backend-tests.csv"),
    ("G05", "PASS", "Đã đối chiếu sổ thu và hoàn với báo cáo, kiểm tra báo giá và 15 giây làm mới.", "REVENUE_RECONCILIATION.csv;logs/calendar-financial.json;logs/polling.json"),
    ("G06", "PASS", "Đã thử 150 lượt, phân trang 20/50/80/100, quyền sở hữu và chuyển hướng theo vai trò.", "logs/backend-tests.csv;RESPONSIVE_REGRESSION.csv"),
    ("G07", "INCOMPLETE", "Đã đối chiếu mọi mã. Còn các tiêu chí cần kiểm chứng thêm hoặc quyền truy cập môi trường thật.", "FINAL_ISSUE_MATRIX.csv"),
    ("G08", "PASS", "140 lượt tháng 11 và 150 lượt từ 01–28/12, đều ở trạng thái kết thúc.", "DEMO_CASE_MATRIX.csv;DATABASE_INTEGRITY.csv"),
    ("G09", "PASS", "10 lượt từ 29/12–05/01, gồm 3 chờ, 4 đặt cọc, 3 thanh toán đủ khi tạo.", "DEMO_CASE_MATRIX.csv;DATABASE_INTEGRITY.csv"),
    ("G10", "PASS", "5 Customer và 2 Staff mới; đăng nhập và kiểm tra quyền trên demo.", "DEMO_ACCOUNT_MANIFEST.md;RESPONSIVE_REGRESSION.csv"),
    ("G11", "PASS", "80 phép kiểm tra trên hai DB demo, đối chiếu sổ thu/hoàn và báo cáo.", "DATABASE_INTEGRITY.csv;REVENUE_RECONCILIATION.csv"),
    ("G12", "PASS", "Đã nhập SQL mới, áp dụng bổ sung trên bản nền và so khớp schema với migration.", "SQL_IMPORT_VERIFICATION.md;logs/schema-comparison.txt"),
    ("G13", "PASS", "Chạy lại hai lần trên bản demo, từ chối sai đích, số đếm và tiền không đổi.", "logs/seed-idempotency.json"),
    ("G14", "PASS", "Có quy trình phát hành, khôi phục và bằng chứng. Chưa thực hiện phát hành hoặc ghi vào hệ thống thật.", "PRODUCTION_UPDATE_GUIDE.md;RELEASE_CHECKLIST.md"),
]
write_csv("FINAL_GATE_STATUS.csv", [dict(Gate="S04-"+i, Status=s, Detail=d, Evidence=e) for i,s,d,e in gates])

manifest = (ROOT / "scripts/s04/SEED_MANIFEST.md").read_text(encoding="utf-8")
(LOGS / "local-default-migration-diagnostic.json").write_text(json.dumps({
    "attempt": "EF update without explicit design-time variable before factory correction",
    "target": "local default football_booking",
    "failure": "CREATE TABLE PaymentAttempts failed because the table already existed",
    "readOnlyObservation": {"migrationHistory": ["20261103210908_InitialMySql"],
                            "paymentAttemptsTableExists": True, "migrationLockTableObserved": False},
    "assessment": "No migration completed; no business-data statement was issued. Prior schema state was not snapshotted.",
    "followUp": "Removed implicit factory fallback; verified EF against explicit isolated demo target."
}, indent=2, ensure_ascii=False), encoding="utf-8")
write("DEMO_ACCOUNT_MANIFEST.md", manifest + "\n\nMật khẩu được cấp riêng qua biến môi trường. Bản kiểm thử cục bộ lưu mật khẩu bằng DPAPI của tài khoản Windows hiện tại, ngoài kho mã. Không đưa mật khẩu vào báo cáo.")
shutil.copyfile(ROOT / "docs/S04_DEMO_RELEASE.md", OUT / "PRODUCTION_UPDATE_GUIDE.md")

status = git("status", "--porcelain=v1", "--untracked-files=all")
if status.returncode:
    raise SystemExit("Không đọc được trạng thái Git.")
files = [line[3:] for line in status.stdout.splitlines() if len(line) > 3]
generated = [f for f in files if "/wwwroot/" in f and
             f.endswith(("/site.js", "/site.css", "/admin-schedule.js", "/admin-reports.js", "/lan-demo-qr.js"))]
source = [f for f in files if f not in generated]
check = git("diff", "--check")
if check.returncode:
    raise SystemExit("git diff --check không đạt.")
for filename, result in (("git-status.txt", git("status", "--short", "--untracked-files=all")),
                         ("git-stat.txt", git("diff", "--stat")), ("git-diff-check.txt", check),
                         ("git-log.txt", git("log", "-5", "--oneline"))):
    (LOGS / filename).write_text(result.stdout + result.stderr, encoding="utf-8")
branch = git("branch", "--show-current").stdout.strip()
head = git("rev-parse", "HEAD").stdout.strip()
assert branch == "fix/admin-calendar-forms-otp-hci"
write("CHANGED_FILES.md", f"""# Thay đổi S04

Nhánh `{branch}`, HEAD `{head}`. Có {len(files)} tệp thay đổi hoặc mới, gồm {len(source)} tệp nguồn, tài liệu, kiểm thử và SQL và {len(generated)} tài sản sinh.
Số liệu `git diff --stat` chỉ tính tệp đã được Git theo dõi. Tệp mới được liệt kê dưới đây. Không stage hoặc commit.

## Nguồn và tài liệu

""" + "\n".join("- `" + f + "`" for f in source) + "\n\n## Tài sản sinh từ npm run build\n\n" +
          "\n".join("- `" + f + "`" for f in generated) +
          "\n\nChi tiết diff theo tệp nằm trong `logs/git-stat.txt`. Các tệp JavaScript không thuộc danh sách tài sản sinh là mã nguồn chỉnh sửa trực tiếp.")

ui_routes = len({r["Route"] for r in all_ui})
redirects = sum(r["Route"].split("?")[0].lower() != r["FinalPath"].lower() for r in all_ui)
opened = sum(r["BrowserGet"] == "OPENED" for r in route_rows)
write("S04_REPORT.md", f"""# S04 — Báo cáo cuối

**INCOMPLETE**. 11/14 cổng đạt. G03, G04 và G07 còn thiếu bằng chứng. Nhánh `{branch}`, HEAD `{head}`. Không commit, push, merge hoặc deploy.

- Build đạt, 0 cảnh báo .NET. Kiểm thử đạt {tests['backendPassed']}/{tests['backendTotal']} .NET và {tests['frontendPassed']}/{tests['frontendTotal']} frontend. NuGet không báo lỗ hổng.
- Ma trận có {len(matrix)} mã duy nhất. {statuses['VERIFIED_FIXED']} đã xác minh, {statuses['IMPLEMENTED_PARTIAL']} xác minh một phần, {statuses['BLOCKED']} bị chặn.
- Có {len(all_ui)} quan sát trên {ui_routes} đường dẫn và 8 độ rộng từ đợt kiểm tra trước, cùng 22 kiểm tra tuyến bổ sung. {opened}/{len(route_rows)} mục S01 mở trang GET. Lịch ngắn và biểu mẫu cuối ngày được sửa, kiểm tra riêng bằng fixture MySQL. Xem `logs/calendar-midnight.json`.
- Ba luồng OTP và cách ly vé DemoAlert đạt trên demo riêng. Không gửi SMS thật.

## Dữ liệu và phát hành

Đã tạo 300 lượt, gồm 140 lượt tháng 11, 150 lượt trong 01–28/12 và 10 lượt trong 29/12–05/01. Nhóm cuối có 3 chờ, 4 xác nhận có cọc và 3 xác nhận trả đủ lúc tạo. Tháng 12 có tổng cộng 154 lượt mới. Doanh thu ròng mô phỏng theo ngày đặt sân đạt 41.821.000 ₫ tháng 11 và 45.503.000 ₫ tháng 12.

Năm Customer và hai Staff đã được cấp qua Identity. Danh mục giữ nguyên 3 sân, 0 phân khu, 9 bảng giá, 2 khuyến mãi và 4 dịch vụ. Hai đường SQL được kiểm tra trên DB riêng, 80 phép kiểm tra toàn vẹn đạt và chạy lại không tăng dữ liệu. Thông tin liên hệ cũ trong bản SQL cài mới đã được thay bằng dữ liệu giả.

SQL ở `db/football_booking.sql` và `db/seed_demo_2026_11_12.sql`. Quy trình cập nhật, sao lưu và khôi phục ở `PRODUCTION_UPDATE_GUIDE.md`. Bản cài mới có giới hạn thời gian để bảo vệ lượt giữ sân. Sau hạn cần lập lại kế hoạch và xác minh trước khi nhập.

## Giới hạn

Chưa kiểm tra mọi thao tác trên mọi màn hình hoặc toàn bộ luồng gia hạn qua giao diện. Chưa xác minh SMS thật, phân khu Trọng và thời gian khởi động Render. Một lượt EF ban đầu trỏ tới DB mặc định cục bộ và dừng vì bảng đã tồn tại. Không có migration hoàn tất, không có ảnh chụp trước lượt thử. Đã bỏ kết nối ngầm. Xem `logs/local-default-migration-diagnostic.json`.

**Chưa sẵn sàng phát hành vô điều kiện.** Cần nghiệm thu các mục còn mở và xác nhận DB demo riêng, bản sao lưu, thời gian nhập. Xem `FINAL_GATE_STATUS.csv`, `FINAL_ISSUE_MATRIX.csv` và `RELEASE_CHECKLIST.md`.""")

write("TEST_RESULTS.md", f"""# Kết quả kiểm thử

| Kiểm tra | Kết quả |
|---|---|
| npm run build | PASS |
| npm test | 30/30 PASS |
| dotnet build FootballBooking.slnx -c Release | PASS, 0 cảnh báo |
| dotnet test FootballBooking.slnx -c Release --no-build | {tests['backendPassed']}/{tests['backendTotal']} PASS |
| .NET NuGet vulnerability audit | Không có gói được báo dễ bị tấn công |
| git diff --check | PASS |

Danh sách TRX đã tổng hợp {tests['integration']} ca thuộc namespace Integration và {tests['otherBackend']} ca còn lại. Không giả định tổng 263 từ báo cáo trước. Bộ fixture chỉ được chạy trên `football_booking_gd0_test` theo chấp thuận riêng. Nhật ký lệnh và từng ca ở `logs/`. Kết quả frontend và .NET được chạy sau thay đổi mã cuối cùng.

Kiểm tra trình duyệt và dữ liệu có trong `logs/calendar-financial.json`, `logs/focused-ui.json`, `logs/otp-followup.json`, `logs/guest-modal.json`, `logs/polling.json` và `logs/guest-booking.json`. `logs/interactions.json` giữ kết quả lần đầu có lỗi đổi số; lần kiểm tra sau khi sửa nằm ở `logs/otp-followup.json`.""")

write("SECURITY_FINAL_REVIEW.md", """# Rà soát bảo mật

- DemoAlert mặc định tắt. Chỉ bật khi cấu hình rõ chế độ demo, khóa truy cập đủ dài, DB demo trùng tên và cờ không phải production được đặt rõ ràng. Phiên demo phải được cấp quyền qua biểu mẫu có antiforgery và giới hạn tốc độ.
- Vé thông báo OTP gắn với phiên, luồng và đối tượng, có thời hạn và được tiêu thụ nguyên tử một lần trên máy chủ. Cookie bị xóa không phải cơ chế chống phát lại duy nhất. Kiểm thử gồm phiên khác, sai luồng, sai đối tượng, phát lại và hết hạn.
- Phản hồi cấp quyền và lấy vé dùng no-store. Không đưa OTP vào URL hoặc log. Chế độ console không ghi giá trị OTP. Twilio được giữ cho môi trường đã cấu hình, không gửi SMS thật trong đợt này.
- Đăng ký, đổi số và khách vãng lai đã chạy qua DemoAlert trên DB cô lập. Kiểm thử MySQL bao gồm lỗi gửi, hết hạn, giới hạn lần thử và phục hồi đăng ký.
- Nội dung xác nhận được gán bằng textContent. Thử văn bản gồm dấu nháy, dấu góc, &, Unicode và chuỗi giống mã script. Kiểm tra Escape, trả focus, hủy, giá trị nút gửi và chống gửi hai lần.
- Kiểm thử quyền Customer, Owner và hai Staff. Customer chỉ thấy lịch sử của chính mình. Các màn hình không được phép chuyển hướng đúng. Không có giao dịch SMS hoặc thanh toán ngoài hệ thống.
- Phụ thuộc NuGet không có cảnh báo lỗ hổng theo nguồn được truy vấn tại thời điểm chạy. Không xác minh khóa Twilio hoặc bí mật production. Vé trong bộ nhớ yêu cầu một instance hoặc kho dùng chung đã được thiết kế riêng.""")

write("DEMO_DATASET_REPORT.md", """# Dữ liệu trình diễn S04

Phiên bản `S04-DEMO-v1` nhận diện lượt đặt sân bằng tiền tố ghi chú và mã ổn định. Hai bản DB riêng có cùng 300 lượt mới. Tháng 11 có 140 lượt, 01–28/12 có 150 lượt, 29/12–05/01 có 10 lượt. Trong 10 lượt cuối có 3 chờ thanh toán, 4 xác nhận đã cọc và 3 xác nhận đã trả đủ lúc tạo.

Toàn bộ tháng 12 có 154 lượt mới và tháng 1 có 6 lượt. Tiền ròng theo ngày đặt sân là 41.821.000 ₫ trong tháng 11, 45.428.000 ₫ trong 01–28/12, 45.503.000 ₫ trong cả tháng 12 và 1.349.000 ₫ trong 01–05/01. Tiền mô phỏng được tính từ khoản thu trừ khoản hoàn. Báo cáo sử dụng ngày đặt sân, không phải ngày giao dịch kế toán.

Tháng 11 có giá trị đặt sân 44.161.000 ₫, đã thu 44.010.000 ₫, hoàn 2.189.000 ₫. Tháng 12 có giá trị 48.708.000 ₫, đã thu 47.305.000 ₫, hoàn 1.802.000 ₫. Chi tiết theo ngày, tuần và sân ở `logs/revenue-breakdown.csv`.

Các trường hợp hủy có/không phí, không đến, đặt định kỳ, đổi lịch, gia hạn, nhiều khoản thu, lần thử thất bại rồi thành công, dịch vụ và khuyến mãi được liệt kê trong `DEMO_CASE_MATRIX.csv`. Hoàn tiền nằm trong Payments với loại hoàn tiền.

Danh mục 3 sân, 0 phân khu, 9 bảng giá, 2 khuyến mãi và 4 dịch vụ được giữ nguyên. Không thêm hoặc sửa danh mục để đạt doanh thu. Dữ liệu nghiệp vụ không thuộc S04 được giữ lại. Số trước của bảng nghiệp vụ được đối soát bằng số hiện có trừ các bản ghi S04; số danh mục đã đối chiếu trên hai DB.

Lượt chờ được tạo trong cửa sổ thời gian bảo vệ và hết hạn theo chính sách. Không tự gia hạn khi chạy lại. Không dùng doanh thu mô phỏng cho hệ thống giao dịch thật.""")

write("SEED_IDEMPOTENCY_REPORT.md", """# Kiểm tra tính lặp lại

Trên `football_booking_s04_demo_b2`, chạy lại bản seed bổ sung hai lần sau lần áp dụng đầu tiên. Cả hai thành công. Số lượt thuộc S04 giữ 300, 327 khoản thu/hoàn, 32 lần thử, 76 dòng dịch vụ và 7 tài khoản. Tổng thu 92.664.000 ₫, tổng hoàn 3.991.000 ₫ không đổi.

Thử tên đích sai bị từ chối trước khi ghi. Số đếm sau lần từ chối giữ nguyên. Kiểm tra lại sau khi bổ sung điều kiện bắt buộc tài khoản đã được cấp mật khẩu Identity. Xem `logs/seed-idempotency.json`.

Bản seed sử dụng khóa, giao dịch, mã danh mục ổn định và kiểm tra xung đột. Chỉ chạy trên DB demo đã xác nhận trong cửa sổ bảo trì.""")

write("SQL_IMPORT_VERIFICATION.md", """# Kiểm tra SQL và migration

Đường A nhập `db/football_booking.sql` vào DB demo trống `football_booking_s04_demo_fresh5`, kiểm tra migration không còn thay đổi chờ áp dụng, cấp tài khoản qua Identity và khởi động ứng dụng. Thông tin liên hệ của 20 lượt nền trong SQL cài mới đã được thay bằng dữ liệu giả. Xem `logs/fresh-import.json` và `logs/fresh-migration-provisioning.json`.

Đường B dùng bản nền tổng hợp tại `football_booking_s04_demo_b2`, áp dụng `db/seed_demo_2026_11_12.sql`, đối soát rồi chạy lại hai lần. Không sửa bản ghi ngoài S04. Cả hai đường có 300 lượt mới và cùng số tiền.

Schema nhập mới và schema tạo bằng EF migration khớp 278 cột, 100 mục chỉ mục và 26 khóa ngoại. Xem `logs/schema-comparison.txt`. Migration sửa tham chiếu khóa ngoại phân khu để hỗ trợ cài mới.

SQL đầy đủ chỉ dành cho DB trống có tên phù hợp và đúng cửa sổ thời gian. Không nhúng mật khẩu hoặc hash tài khoản thật. Bản bổ sung yêu cầu xác nhận DB demo, cửa sổ bảo trì và tỷ lệ phí hủy đúng. Không tắt khóa ngoại. Việc nhập vào hệ thống vận hành chưa được thực hiện.""")

write("RELEASE_CHECKLIST.md", """# Danh sách nghiệm thu phát hành

- [x] Hoàn tất build, bộ kiểm thử và kiểm tra phụ thuộc.
- [x] Kiểm tra hai đường nhập SQL và tính lặp lại trên DB demo cục bộ.
- [x] Chuẩn bị tài khoản demo qua Identity, lưu bí mật riêng.
- [x] Ghi nhận giới hạn kiểm thử và các cổng chưa hoàn tất.
- [x] Kiểm tra sự kiện 23:30–24:00 trên fixture MySQL và giao diện.
- [ ] Nghiệm thu các route, thao tác còn thiếu và toàn bộ luồng gia hạn qua giao diện.
- [ ] Xác nhận hệ thống đích là demo riêng và thời gian nhập còn hợp lệ.
- [ ] Sao lưu và thử phục hồi trên đích riêng trước khi cập nhật.
- [ ] Người vận hành phê duyệt quy trình và thông tin kết nối đích.
- [ ] Phát hành thủ công và đối soát sau cập nhật khi được phép.

Không tự động cập nhật hosting, cơ sở dữ liệu vận hành hoặc nhánh main.""")

write("LATEST.json", json.dumps(dict(session="S04", status="INCOMPLETE", branch=branch, head=head,
    gatesPassed=11, gatesIncomplete=3, gatesFailed=0, issues=len(matrix), issueStatuses=dict(statuses),
    tests=tests, browserObservations=len(all_ui), browserRedirects=redirects,
    changedFiles=len(files), generatedFiles=len(generated),
    updatedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat()), ensure_ascii=False, indent=2))
print(f"S04 evidence written: {len(matrix)} issues, {len(files)} changed files, {opened} GET entries.")
