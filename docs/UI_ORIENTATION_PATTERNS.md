# Pattern định hướng giao diện trong FootballBooking

## Phạm vi và cách đọc

Tài liệu này đối chiếu năm **pattern định hướng giao diện** trong tài liệu học phần với giao diện FootballBooking đang triển khai:

1. Global Navigation
2. Clear Entry Points
3. Hub and Spoke
4. Pyramid
5. Modal Panel

Mỗi pattern được đánh giá theo ba mức:

- **Có, đầy đủ:** pattern đang xuất hiện trong giao diện vận hành thực tế và phục vụ đúng mục đích chính.
- **Có một phần:** đã có cấu trúc hoặc thành phần liên quan, nhưng chưa hoàn chỉnh/nhất quán trong toàn bộ luồng.
- **Chỉ là component mẫu:** có thể tái sử dụng trong hệ thống nhưng chưa áp dụng cho nghiệp vụ thực tế.

---

## 1. Global Navigation — Có, đầy đủ

### Ý nghĩa

**Global Navigation** là khu vực điều hướng chung, xuất hiện nhất quán trên nhiều trang. Nó cung cấp liên kết tới các khu vực/chức năng cấp cao để người dùng luôn biết có thể đi đâu trong hệ thống.

### Mục đích trong FootballBooking

- Cho khách truy cập nhanh đến các khu vực chính: xem sân, dịch vụ, khuyến mãi, tra cứu booking và liên hệ.
- Đặt hành động quan trọng nhất — **Đặt sân ngay** — ở vị trí nhất quán.
- Cho nhân viên/chủ sân truy cập các nghiệp vụ quản trị từ một nơi cố định.
- Cho khách đã đăng nhập chuyển giữa các trang tài khoản mà không phải quay lại trang chủ.

### Vị trí trên website

#### A. Thanh điều hướng website công khai

**Vị trí:** đầu trang của các trang phía khách hàng, ví dụ `/`, `/fields`, `/services`, `/promotions`, `/booking`, `/booking/lookup`.

Thanh này có:

- Logo FootballBooking, quay về trang chủ.
- Các link: **Trang chủ**, **Sân bóng**, **Dịch vụ**, **Khuyến mãi**, **Tra cứu đặt sân**, **Liên hệ**.
- Nút CTA nổi bật: **Đặt sân ngay**.
- Nút **Đăng nhập**, hoặc menu avatar tài khoản sau khi đăng nhập.

Trên màn hình nhỏ, các link được chuyển vào menu trượt từ cạnh màn hình để vẫn giữ đầy đủ lối điều hướng mà không làm chật header.

**Ý nghĩa UX:** người dùng có một “bản đồ cấp cao” luôn sẵn có và có thể bắt đầu đặt sân từ bất kỳ trang công khai nào.

**Mã nguồn:** `src/FootballBooking.Web/Views/Shared/Partials/_PublicNavbar.cshtml`.

#### B. Sidebar quản trị

**Vị trí:** cột trái trong toàn bộ khu vực `/admin/*`, như `/admin/dashboard`, `/admin/schedule`, `/admin/bookings`, `/admin/payments`.

Các chức năng được chia thành ba nhóm:

- **Vận hành:** Tổng quan, Lịch sân, Lịch đặt sân, Thanh toán.
- **Danh mục:** Quản lý sân, Phân khu sân, Dịch vụ, Khuyến mãi.
- **Phân tích & nhân sự:** Báo cáo, Nhân viên & Lương.

Sidebar cũng đánh dấu mục hiện tại và tự ẩn những chức năng mà vai trò hiện tại không được quyền sử dụng.

**Ý nghĩa UX:** giúp nhân viên/chủ sân chuyển nhanh giữa các module nghiệp vụ lớn, đồng thời tránh làm lộ những chức năng không liên quan đến quyền của họ.

**Mã nguồn:** `src/FootballBooking.Web/Areas/Admin/Views/Shared/Partials/_AdminSidebar.cshtml`.

#### C. Điều hướng trong khu vực tài khoản

**Vị trí:** cột trái trên các trang `/account`, `/account/bookings`, `/account/payments`, `/account/profile`, `/account/security`, `/account/help`.

Các mục gồm: **Tổng quan**, **Lịch đặt sân**, **Thanh toán**, **Hồ sơ**, **Bảo mật**, **Hỗ trợ**.

**Ý nghĩa UX:** đây là global navigation ở phạm vi một khu vực (account-level navigation), giúp khách hàng quản lý thông tin cá nhân và lịch sử giao dịch trong cùng một không gian.

**Mã nguồn:** `src/FootballBooking.Web/Views/Shared/Partials/_AccountSidebar.cshtml`.

---

## 2. Clear Entry Points — Có, đầy đủ

### Ý nghĩa

**Clear Entry Points** đưa một số ít tác vụ quan trọng nhất lên vị trí dễ nhận thấy, giúp người dùng biết ngay nên bắt đầu từ đâu thay vì phải duyệt qua nhiều menu.

### Mục đích trong FootballBooking

Với website đặt sân, hai nhu cầu thường gặp nhất là:

1. Người dùng mới muốn tìm sân/giờ trống để đặt.
2. Người dùng đã từng đặt muốn tra cứu booking.

Giao diện đặt hai nhu cầu này ở trang đầu thay vì buộc người dùng đi qua navigation nhiều cấp.

### Vị trí trên website

#### A. Hero của trang chủ

**Vị trí:** phần đầu trang `/`.

Có hai lối vào lớn:

- **Khám phá sân bóng** → dẫn đến `/fields` để người dùng xem các sân trước khi quyết định.
- **Tra cứu đặt sân** → dẫn đến `/booking/lookup` để người dùng đã có mã booking tra cứu ngay.

**Ý nghĩa UX:** phân tách rõ hai nhóm người dùng theo mục tiêu, giảm nhầm lẫn và rút ngắn số bước khởi đầu.

#### B. Form tìm khung giờ nhanh

**Vị trí:** ngay dưới hero trang `/`.

Người dùng chỉ cần:

1. Chọn **Sân muốn đặt**.
2. Chọn **Ngày thi đấu**.
3. Bấm **Xem giờ trống**.

Form chuyển thẳng tới luồng đặt sân với ngữ cảnh sân/ngày đã chọn.

**Ý nghĩa UX:** tạo entry point dựa trên tác vụ thay vì dựa trên cấu trúc menu; đây là lối vào trực tiếp nhất cho mục tiêu cốt lõi của hệ thống: kiểm tra giờ trống và đặt sân.

**Mã nguồn:** `src/FootballBooking.Web/Views/Home/Index.cshtml`.

#### C. CTA “Đặt sân ngay” được lặp lại đúng chỗ

**Vị trí:**

- Header website công khai.
- Menu di động công khai.
- Trang danh sách sân `/fields`.
- Các empty state, ví dụ khi tài khoản chưa có booking.
- Header trang tài khoản với nút **Đặt sân mới**.

**Ý nghĩa UX:** duy trì đường vào tác vụ cốt lõi khi người dùng đã xem nội dung ở các phần khác nhau của website.

---

## 3. Hub and Spoke — Có, đầy đủ trong Admin và Tài khoản

### Ý nghĩa

**Hub and Spoke** tổ chức giao diện quanh một màn hình trung tâm (**hub**). Từ hub, người dùng đi đến các tác vụ/màn hình liên quan (**spokes**) và có thể quay lại hub để tiếp tục chọn việc khác.

### Mục đích trong FootballBooking

Pattern này phù hợp với các khu vực người dùng cần quan sát tổng quan trước, sau đó xử lý một nhánh nghiệp vụ cụ thể. FootballBooking dùng nó chủ yếu ở khu vực quản trị và tài khoản, không phải luồng đặt sân công khai.

### Vị trí trên website

#### A. Hub quản trị: Dashboard

**Vị trí:** `/admin/dashboard` — trang **Tổng quan** của Admin.

Dashboard tập hợp dữ liệu và lối vào các nghiệp vụ liên quan:

- Nút **Lịch sân** → `/admin/schedule`.
- Nút **Thanh toán** → `/admin/payments`.
- Nút **Tạo đặt sân** → `/admin/bookings/create`.
- Link **Xem báo cáo** → `/admin/reports`.
- Link **Xem danh sách** từ phần booking sắp tới → `/admin/bookings`.
- Các metric, bảng lịch hôm nay/sắp tới, biểu đồ doanh thu và mức sử dụng sân hỗ trợ người dùng quyết định nên đi vào nhánh nào tiếp theo.

**Ý nghĩa UX:** thay vì buộc nhân viên phải vào từng module để tìm thông tin, dashboard là điểm tập trung để quan sát và điều phối công việc vận hành.

**Mã nguồn:** `src/FootballBooking.Web/Areas/Admin/Views/Dashboard/Index.cshtml`.

#### B. Hub khách hàng: Tổng quan tài khoản

**Vị trí:** `/account` — trang **Tài khoản của tôi**.

Từ đây, khách hàng có thể đi tới các spoke:

- **Lịch đặt sân**.
- **Lịch sử thanh toán**.
- **Hồ sơ cá nhân**.
- Tác vụ **Đặt sân mới**.
- Chi tiết từng booking gần đây.

Các thẻ số liệu booking đang xử lý, hoàn thành và đã hủy cũng dẫn đến trang lịch đặt sân.

**Ý nghĩa UX:** tập trung các nhu cầu hậu đặt sân của khách hàng vào một nơi, thay vì yêu cầu họ nhớ nhiều URL hoặc tìm qua menu chính.

**Mã nguồn:** `src/FootballBooking.Web/Views/CustomerCenter/Index.cshtml` và `src/FootballBooking.Web/Views/Shared/_AccountLayout.cshtml`.

---

## 4. Pyramid — Có một phần

### Ý nghĩa

Trong tài liệu học phần, **Pyramid** là pattern liên kết một chuỗi màn hình theo thứ tự, thường có điều khiển **Back/Next**. Nó phù hợp khi người dùng cần xử lý các bước tuần tự, như wizard, slideshow hoặc ebook.

### Mục đích trong FootballBooking

Luồng đặt sân và luồng vận hành booking vốn có thứ tự nghiệp vụ rõ ràng. Giao diện sử dụng stepper/trạng thái để giải thích tiến trình và bước tiếp theo cần thực hiện.

### Vị trí trên website

#### A. Stepper trong luồng đặt sân

**Vị trí:** đầu trang `/booking`.

Giao diện hiển thị ba bước:

1. **Sân, ngày, thời lượng**.
2. **Dịch vụ và thông tin**.
3. **Xác nhận & giữ sân**.

Bước 01 được tô màu nổi bật để cho biết ngữ cảnh hiện tại.

**Ý nghĩa UX:** cho khách thấy các yếu tố cần hoàn thành trước khi booking được giữ, từ đó giảm cảm giác không chắc chắn khi điền form.

**Mã nguồn:** `src/FootballBooking.Web/Views/Booking/Create.cshtml`.

#### B. Luồng xử lý booking của nhân viên

**Vị trí:** `/admin/bookings/{id}` — trang chi tiết booking trong Admin.

Giao diện hiển thị sáu trạng thái:

1. Chờ thanh toán.
2. Đã xác nhận.
3. Khách đã đến.
4. Đang sử dụng.
5. Quyết toán.
6. Hoàn thành.

Bước đang diễn ra được tô màu thương hiệu, bước hoàn tất có màu xanh và bước chưa tới hiển thị trung tính. Ngay dưới nội dung còn có panel **Bước tiếp theo** hướng dẫn nhân viên hành động phù hợp theo trạng thái hiện tại.

**Ý nghĩa UX:** giúp nhân viên hiểu booking đang đứng ở đâu trong vòng đời nghiệp vụ và tránh thao tác sai thứ tự.

**Mã nguồn:** `src/FootballBooking.Web/Areas/Admin/Views/Bookings/Details.cshtml`.

### Giới hạn hiện tại

FootballBooking chưa phải Pyramid hoàn chỉnh cho phía khách hàng vì:

- Stepper đặt sân đang hiển thị các bước, nhưng không phải ba màn wizard độc lập với nút **Quay lại/Tiếp tục** cho từng bước.
- Người dùng chưa thể nhấp lên stepper để quay lại bước trước.
- Chỉ báo tiến trình chưa được duy trì xuyên suốt sang trang thanh toán và trang thành công.

**Kết luận:** có **luồng tuần tự và chỉ báo bước**, nhưng cần bổ sung điều hướng back/next và trạng thái xuyên trang nếu muốn triển khai Pyramid hoàn chỉnh.

---

## 5. Modal Panel — Có một phần; component mẫu đã có

### Ý nghĩa

**Modal Panel** là panel nổi phủ lên giao diện hiện tại, tạm thời giới hạn người dùng xử lý một quyết định hoặc một tác vụ trước khi tiếp tục. Pattern này đặc biệt phù hợp với xác nhận hành động có rủi ro.

### Mục đích trong FootballBooking

- Xác nhận các hành động như hủy booking, xóa bản ghi, hoặc thao tác không thể đảo ngược.
- Giữ người dùng trong ngữ cảnh trang hiện tại, không cần điều hướng sang một trang chỉ để xác nhận.
- Trên màn hình nhỏ, hiển thị navigation trong drawer để tránh chiếm diện tích cố định.

### Vị trí trên website

#### A. Component confirmation modal

**Vị trí hiện tại:** trang Design System, route `/design-system` (mục demo component).

Component có:

- Overlay phủ toàn màn hình.
- Vai trò truy cập `role="dialog"`.
- Tiêu đề và mô tả.
- Nút hủy.
- Nút xác nhận.

**Mã nguồn component:** `src/FootballBooking.Web/Views/Shared/Partials/_ConfirmationModal.cshtml`.

**Mã nguồn nơi minh họa:** `src/FootballBooking.Web/Views/DesignSystem/Index.cshtml`.

**Ý nghĩa UX:** đây là component sẵn sàng tái sử dụng cho xác nhận thao tác. Tuy nhiên, tại thời điểm đánh giá, component đang được dùng như demo trong Design System, chưa được gắn vào các thao tác nghiệp vụ thực tế.

#### B. Mobile navigation drawer — liên quan kỹ thuật, nhưng không phải confirmation modal

**Vị trí:**

- Menu mobile công khai trên mọi trang public.
- Sidebar mobile trong khu vực `/admin/*`.

Các panel này cũng dùng overlay và có nút đóng, nhưng mục đích là **điều hướng trên màn hình nhỏ**, không phải bắt buộc người dùng xác nhận hành động.

**Ý nghĩa UX:** cung cấp global navigation dễ truy cập trên mobile mà vẫn giữ nội dung trang chính gọn gàng.

**Mã nguồn:**

- `src/FootballBooking.Web/Views/Shared/Partials/_PublicNavbar.cshtml`.
- `src/FootballBooking.Web/Areas/Admin/Views/Shared/Partials/_AdminSidebar.cshtml`.

### Giới hạn hiện tại

Một số thao tác có rủi ro vẫn dùng xác nhận trình duyệt đơn giản hoặc nút submit trực tiếp. Để tận dụng pattern tốt hơn, có thể áp dụng confirmation modal cho:

- Hủy booking.
- Xóa/quản lý dịch vụ hoặc khuyến mãi.
- Các hành động quyết toán/hoàn tiền có tác động tài chính.

**Kết luận:** infrastructure của Modal Panel đã tồn tại, nhưng việc áp dụng vào nghiệp vụ thực tế mới ở mức hạn chế.

---

## Bảng kết luận

| Pattern | Tình trạng | Bằng chứng chính |
|---|---|---|
| Global Navigation | Có, đầy đủ | Public navbar, Admin sidebar, Account sidebar |
| Clear Entry Points | Có, đầy đủ | Hero homepage, form tìm giờ trống, CTA đặt sân |
| Hub and Spoke | Có, đầy đủ trong các khu vực chuyên biệt | Admin dashboard và Customer Center |
| Pyramid | Có một phần | Stepper đặt sân, luồng xử lý booking trong Admin |
| Modal Panel | Có một phần / component mẫu | Confirmation modal ở Design System; mobile navigation drawers |

## Kết luận chung

FootballBooking đã triển khai mạnh các pattern giúp người dùng tìm điểm bắt đầu và di chuyển giữa các khu vực chính: **Global Navigation**, **Clear Entry Points** và **Hub and Spoke**. Luồng đặt sân và vận hành booking đã có nền tảng của **Pyramid**, nhưng chưa có wizard đa trang với back/next hoàn chỉnh. **Modal Panel** đã có component tái sử dụng, cần được áp dụng nhiều hơn vào các thao tác nghiệp vụ có rủi ro.
