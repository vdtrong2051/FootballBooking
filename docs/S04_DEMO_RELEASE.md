# S04 — Quy trình cập nhật bản trình diễn

## Phạm vi và điều kiện

Chỉ thực hiện sau khi người dùng nghiệm thu. Không nhập dữ liệu mô phỏng vào cơ sở dữ liệu chứa giao dịch thật. Người vận hành phải xác nhận tên máy chủ, tên cơ sở dữ liệu, chủ sở hữu, bản sao lưu và phạm vi dữ liệu trước khi chạy bất kỳ lệnh ghi nào. Nếu đích chứa dữ liệu vận hành, tạo cơ sở dữ liệu trình diễn riêng từ nguồn đã được phép và làm sạch thông tin cá nhân. Dừng khi chưa xác định được đích.

`render.yaml` triển khai Docker từ `main` và theo dõi `src/**` cùng các tệp build được liệt kê. `vercel.json` xây dựng tài sản tĩnh từ `main`. Hai dịch vụ không tự nhập `db/football_booking.sql` vào MySQL khi đẩy mã. `Program.cs` không tự chạy EF migration khi khởi động. `docker-compose.yml` chỉ nhập SQL khi khởi tạo volume MySQL trống. Giữ nguyên dữ liệu và cấu hình triển khai hiện có.

**Lưu ý khi chạy EF từ CLI**. `ApplicationDbContextFactory` ưu tiên `FOOTBALLBOOKING_CONNECTION_STRING`, sau đó dùng `ConnectionStrings__DefaultConnection`. Factory dừng khi cả hai biến đều trống. Trước mỗi lệnh EF, nạp bí mật của đúng DB demo vào hai biến, xác nhận máy chủ và tên DB trong phiên bảo mật. Không đưa chuỗi kết nối vào tham số dòng lệnh hoặc nhật ký.

## Kiểm tra trước khi ghi

Chọn đúng kết nối MySQL được quản trị viên cấp qua `mysql_config_editor` hoặc kho bí mật. Dùng tên đăng nhập đã cấu hình, ví dụ `s04-demo`, không đưa mật khẩu vào câu lệnh hoặc nhật ký. Các truy vấn sau chỉ đọc.

```sql
SELECT DATABASE() AS TargetDatabase, @@hostname AS ServerName, VERSION() AS ServerVersion;
SELECT MigrationId, ProductVersion FROM __EFMigrationsHistory ORDER BY MigrationId;
SELECT Code, Status, ZoneId FROM Fields ORDER BY Code;
SELECT Code, IsActive FROM FieldZones ORDER BY Code;
SELECT f.Code, COUNT(*) AS HoursCount FROM Fields f JOIN FieldOperatingHours h ON h.FieldId=f.Id GROUP BY f.Code;
SELECT f.Code, p.Name, p.RuleType, p.StartMinute, p.EndMinute, p.PricePerHour, p.IsActive
FROM PricingRules p JOIN Fields f ON f.Id=p.FieldId ORDER BY f.Code, p.Priority;
SELECT Code, IsActive, StartsAtUtc, EndsAtUtc FROM PromoCodes ORDER BY Code;
SELECT Code, IsActive, UnitPrice FROM Services ORDER BY Code;
SELECT COUNT(*) AS ExistingBookings FROM Bookings;
SELECT COUNT(*) AS SyntheticBookings FROM Bookings WHERE Note LIKE 'S04-DEMO-v1|%';
```

Kiểm tra các mã `F5A`, `F5B`, `F7A`, dịch vụ và mã khuyến mãi trong kế hoạch, giờ hoạt động, giá theo ngày và quyền tài khoản. So sánh `information_schema` với schema đã kiểm chứng và danh sách migration trong SQL. Sao lưu bằng công cụ quản trị của nhà cung cấp và thử phục hồi sang một cơ sở dữ liệu riêng. Không chạy `dotnet ef database update` trên cơ sở dữ liệu vận hành khi chưa có phê duyệt riêng.

Nếu bản demo hiện có cần migration, chỉ thực hiện sau khi duyệt danh sách migration và xác nhận bản sao lưu. Nạp kết nối đã xác nhận vào hai biến theo hướng dẫn trên.

```powershell
$target = 'football_booking_s04_demo_release'
$connection = [System.Data.Common.DbConnectionStringBuilder]::new()
$connection.set_ConnectionString($env:FOOTBALLBOOKING_CONNECTION_STRING)
if ($connection['database'] -ne $target -or $target -notmatch '^football_booking_.+_demo_') {
  throw 'Sai đích demo đã xác nhận.'
}
dotnet ef migrations list --project src/FootballBooking.Infrastructure --startup-project src/FootballBooking.Web --configuration Release --no-build
if ($LASTEXITCODE -ne 0) { throw 'Không đọc được migration.' }
# Dừng để đối chiếu và duyệt migration còn chờ trước khi cập nhật.
```

Sau khi duyệt, chạy `dotnet ef database update` với cùng tham số dự án, cấu hình và phiên kết nối. Nếu có chênh lệch schema không giải thích được, dừng và kiểm tra trên bản sao riêng.

## Cài đặt mới vào cơ sở dữ liệu trình diễn trống

Tạo một cơ sở dữ liệu riêng có tên dạng `football_booking_s04_demo_*` và xác nhận không có bảng. Bản SQL hiện tại bảo vệ thời gian từ 28/12/2026 05:00 UTC đến trước 29/12/2026 11:00 UTC để các lượt đặt lịch tương lai còn hợp lệ. Sau mốc này cần lập lại kế hoạch thời gian có kiểm chứng và nghiệm thu lại trước khi nhập mới. Không sửa thời gian hoặc trạng thái của giao dịch thật để vượt kiểm tra.

Trong PowerShell, đặt tên đích rõ ràng và kiểm tra mã thoát sau từng bước. Lệnh ví dụ chỉ chạy sau khi người vận hành đã xác nhận đúng đích.

```powershell
$target = 'football_booking_s04_demo_release'
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
Get-Content -LiteralPath 'db/football_booking.sql' -Raw -Encoding utf8 |
  mysql --login-path=s04-demo --database=$target --default-character-set=utf8mb4 --batch
if ($LASTEXITCODE -ne 0) { throw 'Nhập SQL thất bại. Dừng và kiểm tra bản sao riêng.' }
```

SQL chỉ nhập vào cơ sở dữ liệu trống. Không dùng `--force`, `FOREIGN_KEY_CHECKS=0`, `DROP DATABASE` hoặc `TRUNCATE`. Dùng migration EF tương ứng nếu có chênh lệch đã được phê duyệt. Bản SQL chứa định danh tài khoản chờ cấp quyền, không chứa mật khẩu.

## Cấp tài khoản và cập nhật bổ sung

Trong một phiên quản trị bảo mật, nạp kết nối MySQL của **đúng cơ sở dữ liệu trình diễn** vào `ConnectionStrings__DefaultConnection` từ kho bí mật. Bảo đảm `DB_HOST` không trỏ sang đích khác. Cấp bảy mật khẩu riêng, đủ mạnh qua `S04Demo__Passwords__customer01` đến `customer05` và `staff01`, `staff02`. Không ghi mật khẩu vào tệp hoặc nhật ký. Đặt `S04Demo__ExpectedDatabase` bằng tên đích đã xác nhận, `S04Demo__AllowIsolatedTarget=true`. Với máy chủ từ xa đã được phê duyệt, đặt thêm `S04Demo__AllowRemote=true` trong riêng phiên cấp quyền. Giữ `SEED_OWNER_ON_STARTUP=false` và `SEED_FIELDS_ON_STARTUP=false`.

```powershell
dotnet run --project src/FootballBooking.Web -c Release --no-launch-profile -- --s04-provision-demo
if ($LASTEXITCODE -ne 0) { throw 'Cấp tài khoản thất bại. Dừng cập nhật.' }
```

Đối với cơ sở dữ liệu demo hiện có, bỏ qua bước nhập SQL đầy đủ. Chỉ tiếp tục sau khi đã so sánh schema, danh mục, quyền và các bản ghi xung đột. Tạm dừng ghi đặt sân trong cửa sổ bảo trì. Tham số tỷ lệ phí hủy dưới đây phải khớp `BookingPolicy__LateCancellationFeePercent` của bản demo đã xác nhận. Ví dụ đã kiểm chứng dùng 10%.

```powershell
$init = "SET @s04_demo_isolated=1,@s04_maintenance_window=1,@s04_expected_database='$target',@s04_late_cancellation_fee_percent=10"
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
Get-Content -LiteralPath 'db/seed_demo_2026_11_12.sql' -Raw -Encoding utf8 |
  mysql --login-path=s04-demo --database=$target --default-character-set=utf8mb4 --batch "--init-command=$init"
if ($LASTEXITCODE -ne 0) { throw 'Cập nhật bị từ chối. Kiểm tra lỗi và đối soát trước khi thử lại.' }
```

Script ánh xạ mã danh mục, kiểm tra xung đột và khóa tên cơ sở dữ liệu, dùng giao dịch và có thể chạy lại. Không dùng `--force`. Nếu một câu lệnh lỗi, kết thúc kết nối để giao dịch chưa hoàn tất được hoàn tác. Không sửa bản ghi không thuộc S04. Trước lần chạy mới, lịch tương lai phải còn nằm trong tương lai. Chạy lại không gia hạn các lượt giữ sân cũ.

## Cấu hình và thứ tự triển khai

1. Sao lưu, xác nhận cơ sở dữ liệu demo riêng và thử phục hồi. Chụp số đếm danh mục và tài khoản hiện có, tạm dừng ghi trong cửa sổ bảo trì.
2. Dùng bản build S04 đã duyệt để nhập mới hoặc áp dụng migration và cấp tài khoản, sau đó chạy seed bổ sung khi phù hợp. Đối soát trước khi phát hành ứng dụng tương thích theo phê duyệt của người dùng.
3. Cấu hình dịch vụ demo riêng với kết nối trỏ đúng đích. Khi cần OTP trình diễn, đặt `Sms__Provider=DemoAlert`, `Sms__AllowDemoOtp=true`, `Sms__IsRealProduction=false`, `Sms__DemoDatabaseName` bằng tên đích và `Sms__DemoAccessKey` bằng bí mật riêng ít nhất 32 ký tự. Truy cập `/demo-access` bằng khóa qua biểu mẫu. Chỉ dùng trên bản demo đã cô lập và bảo vệ truy cập. Với nhiều instance, vé OTP trong bộ nhớ không chia sẻ, cần thiết kế lưu trữ dùng chung trước khi bật.
4. Với hệ thống vận hành thật, giữ DemoAlert tắt. Nếu dùng SMS thật, cấu hình `Sms__Provider=Twilio` và các bí mật `Sms__Twilio__AccountSid`, `Sms__Twilio__AuthToken`, `Sms__Twilio__From` theo quy trình quản trị. Không gửi SMS thử đến số bất kỳ.
5. Kiểm tra `/health`, đăng nhập từng vai trò, số đếm, lịch, thanh toán và báo cáo. Đối chiếu số tiền với sổ thanh toán. Kiểm tra lượt giữ sân hết hạn theo thời gian thực; dữ liệu không tự gia hạn.

## Đối soát sau cập nhật

```sql
SELECT DATE_FORMAT(BookingDate,'%Y-%m') AS Period, Status, COUNT(*) AS Total
FROM Bookings WHERE Note LIKE 'S04-DEMO-v1|%'
GROUP BY DATE_FORMAT(BookingDate,'%Y-%m'), Status ORDER BY Period, Status;
SELECT COUNT(*) AS InvalidPending FROM Bookings
WHERE Note LIKE 'S04-DEMO-v1|%' AND Status=1 AND BookingDate NOT BETWEEN '2026-12-29' AND '2027-01-05';
SELECT SUM(TotalAmount) AS Gross, SUM(PaidAmount) AS Collected,
       SUM(RefundedAmount) AS Refunds, SUM(PaidAmount-RefundedAmount) AS Net
FROM Bookings WHERE Note LIKE 'S04-DEMO-v1|%';
SELECT r.Name, COUNT(*) AS Accounts FROM AspNetUserRoles ur JOIN AspNetRoles r ON r.Id=ur.RoleId
JOIN AspNetUsers u ON u.Id=ur.UserId WHERE u.Email LIKE 's04.%@example.com' GROUP BY r.Name;
```

So sánh sổ thu/hoàn theo từng booking, kiểm tra khóa ngoại và không trùng lịch sân. Kết quả phải đúng 300 booking, 5 Customer, 2 Staff và số đếm danh mục không đổi. Đối chiếu lại sau lần chạy thứ hai. Không coi doanh thu mô phỏng là doanh thu thực.

## Khôi phục

Khi thất bại, dừng ghi trên bản demo, lưu thông tin chẩn đoán đã loại bí mật và xác định giao dịch đã commit hay chưa. Ưu tiên khôi phục bản sao sang một cơ sở dữ liệu riêng, kiểm chứng rồi xin phê duyệt chuyển kết nối. Nếu cần hoàn tác dữ liệu đã commit, quản trị viên phải lập phương án theo định danh `S04-DEMO-v1` và kiểm tra mọi quan hệ trước khi phê duyệt. Không xóa hàng loạt hay phục hồi đè lên dữ liệu vận hành. Quay lại bản ứng dụng trước theo quy trình phát hành được duyệt.

Render gói miễn phí có thể ngủ và lần truy cập đầu chậm hoặc trả 503. Theo dõi `/health` và thời gian khởi động sau khi được phép kiểm tra môi trường thực. Cần xác nhận riêng cấu hình, thời gian và chi phí trước khi thay đổi gói.
