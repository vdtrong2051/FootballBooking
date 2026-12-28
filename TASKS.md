# Trạng thái công việc

## Phạm vi hiện tại

S04 — kiểm thử hồi quy, dữ liệu trình diễn và chuẩn bị phát hành trên MySQL 8.
Trạng thái nghiệm thu nằm trong `S04_Final/S04_REPORT.md` ở thư mục bằng chứng
bên ngoài repository. Chờ người dùng nghiệm thu trước khi phát hành.

## Nền tảng hiện tại

- .NET 10, ASP.NET Core MVC, Razor, EF Core và ASP.NET Core Identity.
- MySQL 8 là nguồn dữ liệu. Bộ kiểm thử tích hợp dùng riêng
  `football_booking_gd0_test` qua `FOOTBALLBOOKING_TEST_CONNECTION`.
- Fixture tạo lại cơ sở dữ liệu kiểm thử. Không trỏ biến kiểm thử vào cơ sở
  dữ liệu trình diễn hoặc dữ liệu vận hành.
- Giao diện dùng Tailwind, Preline và FullCalendar.

## Dữ liệu trình diễn S04

- `db/football_booking.sql` dành cho cơ sở dữ liệu demo trống đã xác nhận.
- `db/seed_demo_2026_11_12.sql` bổ sung dữ liệu có kiểm tra vào cơ sở dữ liệu
  demo riêng. Cấp tài khoản qua `--s04-provision-demo`.
- Mật khẩu chỉ được cấp bằng biến môi trường hoặc kho bí mật được bảo vệ.
- Xem quy trình phát hành trong `S04_Final/PRODUCTION_UPDATE_GUIDE.md`.
- Không trộn giao dịch mô phỏng với dữ liệu khách hàng thật.

## Quy tắc tiếp tục

- Chỉ thực hiện phạm vi được yêu cầu. Không tự triển khai hoặc thay đổi dữ liệu vận hành.
- Chạy kiểm thử phù hợp và ghi rõ phần chưa xác minh trước khi đánh dấu hoàn tất.
