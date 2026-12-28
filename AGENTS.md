# AGENTS.md

## 1. Project identity

This repository contains **Football Field Booking & Management System**, a web application for a mini-football-field business.

The application has two UI zones:

- Public website for visitors and customers.
- Internal administration area for `Owner` and `Staff`.

Guests can create bookings without registering or logging in.

Before changing architecture, database design, routes, or business behavior, read:

- `docs/PROJECT_SPEC.md`
- `docs/ARCHITECTURE.md`
- `docs/DATABASE.md`
- `docs/BUSINESS_RULES.md`
- `docs/UI_ROUTES.md`
- `docs/TESTING.md`
- `docs/IMPLEMENTATION_PLAN.md`
- `docs/SETUP_AND_RUN.md`
- `TASKS.md`

`TASKS.md` defines the current permitted scope. Do not implement later phases unless the user explicitly requests them.

---

## 2. Required technology stack

### Platform and backend

- .NET 10 LTS
- C# with nullable reference types enabled
- ASP.NET Core MVC 10
- ASP.NET Core Areas for the internal administration UI
- ASP.NET Core Identity
- Entity Framework Core 10
- MySQL 8 (production and local development)
- System.Text.Json
- LINQ

### Frontend

- Razor Views (`.cshtml`)
- HTML5
- Tailwind CSS
- Preline UI
- JavaScript without a SPA framework
- FullCalendar for the internal field schedule
- Chart.js for reports and dashboards
- Heroicons

### Testing

- xUnit
- ASP.NET Core integration testing
- MySQL integration tests use the dedicated `football_booking_gd0_test` database. Set `FOOTBALLBOOKING_TEST_CONNECTION` in the execution shell. The fixture recreates that database; never point it at a demo or production database.

Do not replace the stack with React, Angular, Vue, Blazor, MAUI, microservices, MongoDB, or another database without explicit instruction.

---

## 3. Solution architecture

Use a pragmatic modular monolith:

```text
FootballBooking.sln
├── src/
│   ├── FootballBooking.Web
│   ├── FootballBooking.Application
│   ├── FootballBooking.Domain
│   └── FootballBooking.Infrastructure
└── tests/
    └── FootballBooking.Tests
```

Dependency direction:

```text
FootballBooking.Web
    → FootballBooking.Application
    → FootballBooking.Domain

FootballBooking.Infrastructure
    → FootballBooking.Application
    → FootballBooking.Domain

FootballBooking.Tests
    → projects under test
```

Rules:

- `Domain` must not depend on Web, Application, or Infrastructure.
- `Application` may depend only on Domain.
- `Infrastructure` implements interfaces defined by Application and may depend on Domain.
- `Web` handles HTTP, model binding, authorization, Razor Views, and calls Application services.
- Controllers must not contain complex pricing, availability, payment, cancellation, or reporting logic.
- Razor Views must not contain business logic or database queries.
- Do not create a generic repository for every entity. Use `ApplicationDbContext` through focused services unless a real abstraction is required.
- Do not add CQRS or a mediator framework in the first version.

Request flow:

```text
HTTP request
→ Controller
→ Application service
→ EF Core DbContext / infrastructure service
    → MySQL 8
→ ViewModel or JSON response
→ Razor View / JavaScript component
```

---

## 4. Account and access model

Technical account roles:

- `Customer`
- `Owner`
- `Staff`

Internal roles are only:

- `Owner`
- `Staff`

A guest is not a role and does not exist in `AspNetUsers`.

Public routes are available to anonymous visitors unless explicitly protected.

Internal routes must use the `Admin` Area and begin with `/admin`.

Authorization rules:

- `Owner`: full internal access.
- `Staff`: operational access only.
- `Customer`: customer account pages only.
- Guest: public booking and lookup only.

Hiding a menu item is not authorization. Every protected action must enforce a role or policy on the server.

Do not show an “Admin login” link in the public navbar. Internal users access `/admin/login` directly. When an authenticated `Owner` or `Staff` visits the public website, the account menu may show **Vào trang quản trị**.

---

## 5. Data ownership rules

MySQL is the source of truth for persistent business data.

Store in MySQL:

- Users and roles
- Fields and images
- Operating hours
- Field blocks and maintenance
- Pricing rules
- Bookings
- Booking services
- Payments and refunds
- Promotions and usages
- Notifications
- Reviews
- OTP requests
- Activity logs

JSON is permitted only for:

- `appsettings.json`
- development settings
- seed files
- import/export payloads
- API responses
- serialized before/after values in audit records

Never use standalone JSON files as the source of truth for users, bookings, prices, schedules, payments, or audit logs.

Use EF Core migrations for schema changes. Do not manually edit the production database schema.

Do not hard-delete records required for booking, financial, or audit history. Prefer status-based deactivation.

---

## 6. Identity and key conventions

Use `Guid` keys for application entities and Identity:

```csharp
ApplicationUser : IdentityUser<Guid>
IdentityRole<Guid>
```

Use UTC for audit timestamps, token expiration, created/updated timestamps, and payment processing timestamps.

Business schedule dates and minute offsets are interpreted in the configured business time zone.

Default business time zone:

```text
Asia/Ho_Chi_Minh
```

Do not use the server machine’s local time directly. Access time through an injected clock abstraction.

---

## 7. Money conventions

Store Vietnamese currency as `long` in VND.

```text
350000 = 350,000 VND
```

Do not use `double` or `float` for money.

Amount fields include:

- `CourtAmount`
- `ServiceAmount`
- `DiscountAmount`
- `CancellationFeeAmount`
- `RefundedAmount`
- `TotalAmount`
- `PaidAmount`

All totals must be calculated on the server. JavaScript values are display-only and cannot be trusted.

---

## 8. Booking date and time conventions

A booking uses:

- `BookingDate` (`DateOnly`)
- `StartMinute` (`int`)
- `EndMinute` (`int`)

Examples:

```text
06:00 = 360
18:30 = 1110
23:00 = 1380
```

Validation:

```text
0 <= StartMinute < EndMinute <= 1440
```

Overlap condition:

```text
newStartMinute < existingEndMinute
&& newEndMinute > existingStartMinute
```

Adjacent bookings do not overlap:

```text
08:00–09:00 and 09:00–10:00 are valid.
```

Availability is advisory in the UI and authoritative in the backend.

Before creating or confirming a booking:

1. Validate the field status.
2. Validate operating hours.
3. Validate field blocks and maintenance.
4. Validate active booking overlap.
5. Calculate price again.
6. Validate promotion again.
7. Perform a final check inside a transaction.

Serialize booking writes per `FieldId + BookingDate` with the existing MySQL booking write lock and database transaction. Preserve the locking and conflict checks when adding demonstration data.

---

## 9. Stable enums

Booking statuses:

- `PendingPayment`
- `Confirmed`
- `CheckedIn`
- `InProgress`
- `Completed`
- `Cancelled`
- `NoShow`
- `Expired`

Payment statuses:

- `Unpaid`
- `PartiallyPaid`
- `Paid`
- `RefundPending`
- `PartiallyRefunded`
- `Refunded`
- `Failed`

Booking sources:

- `GuestWeb`
- `CustomerAccount`
- `Staff`
- `Owner`
- `WalkIn`

Field statuses:

- `Active`
- `TemporarilyClosed`
- `Maintenance`
- `Inactive`

Do not persist translated Vietnamese labels as status values. Persist enum values and translate them in the UI.

Booking status and payment status are separate concepts.

---

## 10. Coding standards

- Enable nullable reference types.
- Use file-scoped namespaces.
- Prefer `sealed` classes when inheritance is not required.
- Use async database APIs.
- Pass `CancellationToken` through controllers, services, and EF Core calls where appropriate.
- Use dependency injection.
- Use DTOs, commands, query models, or ViewModels at boundaries.
- Do not expose EF Core entities directly through JSON APIs.
- Validate all user input on the server.
- Use data annotations only for simple form rules; keep cross-field and business validation in services.
- Avoid magic strings and magic numbers.
- Source-code identifiers must be English.
- User-facing text can be Vietnamese.
- Keep methods focused and small enough to test.
- Avoid unnecessary packages.
- Do not suppress compiler warnings without a documented reason.
- Never commit secrets, passwords, connection credentials, OTP values, or payment keys.

---

## 11. UI rules

Public pages use:

```text
Views/Shared/_PublicLayout.cshtml
```

Admin pages use:

```text
Areas/Admin/Views/Shared/_AdminLayout.cshtml
```

Rules:

- Use Tailwind CSS and Preline UI consistently.
- Do not mix Bootstrap with Tailwind.
- Use Heroicons consistently.
- Build reusable Razor partials, View Components, and Tag Helpers where appropriate.
- FullCalendar is for internal schedule management.
- Public booking uses a simpler date and available-slot selector optimized for mobile.
- Every asynchronous UI must include loading, empty, success, and error states.
- Statuses must use text plus color, not color alone.
- Destructive actions require confirmation and a server-side permission check.
- Public pages must remain usable without JavaScript where practical; booking slot interaction may progressively enhance with JavaScript.

---

## 12. Security rules

- Use ASP.NET Core Identity.
- Use secure cookies and HTTPS outside development.
- Protect state-changing forms with antiforgery tokens.
- Use role- or policy-based authorization.
- Rate-limit login, booking lookup, OTP send, and OTP verify endpoints.
- Normalize phone numbers before comparison.
- Do not expose full customer histories using only a phone number.
- Booking lookup requires booking code plus phone number.
- Full history requires authenticated customer access or OTP verification.
- Never log password hashes, plaintext passwords, OTP values, access tokens, or payment secrets.
- Validate uploaded file type, extension, size, and generated storage name.
- Staff cannot access Owner-only employee management, financial reports, system settings, activity-log administration, or unrestricted refunds.

---

## 13. Audit rules

Record activity for important state changes:

- Login result where appropriate
- Booking create/update/cancel/status change
- Payment create/update/refund
- Pricing change
- Field block or maintenance change
- Service and promotion change
- Staff account create/lock/unlock
- System setting change

An activity record should contain:

- Actor user ID when available
- Action name
- Entity type and entity ID
- Before JSON when useful
- After JSON when useful
- UTC timestamp
- IP address
- User-agent summary
- Correlation ID

Audit records are append-only from normal application operations.

---

## 14. Testing requirements

At minimum, test:

- Booking overlap boundaries
- Active and expired temporary holds
- Field operating-hour validation
- Field block validation
- Pricing priority
- Booking spanning multiple pricing intervals
- Promotion eligibility and usage limits
- Guest booking without an account
- Customer-linked booking
- Owner and Staff authorization
- Booking status transitions
- Payment status calculation
- Cancellation eligibility and fee
- Activity-log creation for sensitive changes
- Concurrent booking attempts on the same field and date

Before completing a code task, run:

```bash
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```

When EF Core schema changes, configure the confirmed target through
`FOOTBALLBOOKING_CONNECTION_STRING` or `ConnectionStrings__DefaultConnection`
in the current shell. The design-time factory requires an explicit connection.

```bash
dotnet ef migrations add <MigrationName> \
  --project src/FootballBooking.Infrastructure \
  --startup-project src/FootballBooking.Web

dotnet ef database update \
  --project src/FootballBooking.Infrastructure \
  --startup-project src/FootballBooking.Web
```

When frontend assets change:

```bash
npm ci
npm run build
```

For local active development, use:

```bash
npm run dev
```

and in another terminal:

```bash
dotnet watch --project src/FootballBooking.Web
```

If a required command cannot be run, state exactly why.

---

## 15. Change discipline

Before editing:

1. Read `TASKS.md`.
2. Read relevant documents under `docs/`.
3. Inspect existing code and tests.
4. Identify assumptions.
5. Keep the task inside the current milestone.

After editing:

1. Run relevant checks.
2. Review the diff.
3. Update tests.
4. Update `TASKS.md` only when the requested task is actually complete.
5. Summarize changed files and important decisions.
6. Report remaining risks or unverified behavior.

Do not claim a feature works unless it was implemented and verified.

Do not perform unrelated refactors while completing a narrow task.

## Vietnamese UI and Visual Quality Rules

### Language

* All user-facing text must be written in natural Vietnamese with full diacritics.
* This includes navigation, headings, buttons, labels, placeholders, validation messages, empty states, notifications, chart labels, table columns, filters and confirmation dialogs.
* Do not expose English enum names directly to users.
* Source-code identifiers, class names, property names and route names remain in English.
* Do not mix Vietnamese and English in the same interface unless the English term is a proper product or technical name.
* Currency must be displayed as Vietnamese đồng, for example `350.000 ₫`.
* Dates shown to users use Vietnamese formatting, for example `25/07/2026`.
* Time uses the 24-hour format.

### Product Style

The product is a practical football-field booking and operations system for a Vietnamese business.

The visual direction is:

* Modern but restrained.
* Professional rather than playful.
* Operationally efficient.
* Suitable for both desktop and mobile.
* Clear enough for staff who use the system repeatedly every day.

### Design Tokens

Use a consistent design system:

* Primary brand: dark field green.
* Accent: warm amber used sparingly for important actions.
* Text: dark slate.
* Page background: very light neutral gray.
* Cards: white with subtle borders.
* Destructive actions: red.
* Success state: green.
* Warning state: amber.
* Information state: blue.
* Font family: Inter with Vietnamese character support.
* Content width: approximately 1200–1280px on public pages.
* Use an 8px spacing rhythm.
* Use moderate border radius, not oversized pill-shaped containers.
* Use subtle shadows only when elevation is needed.

### Prohibited Visual Patterns

Do not generate:

* Gradient-heavy sections.
* Glassmorphism.
* Neon colors.
* Excessive shadows.
* Excessively rounded cards.
* Huge marketing headings that push useful information below the fold.
* Emoji as interface icons.
* Random illustrations unrelated to football-field booking.
* Decorative charts with fake data.
* English placeholder content.
* Lorem ipsum.
* Generic names such as “Product 1”, “User 1” or “Example Service”.
* A different visual style for every page.
* A card around every piece of content.
* Tables with too much empty spacing.
* Mobile layouts that merely shrink the desktop layout.

### Vietnamese Sample Data

Use realistic Vietnamese development data:

* Field names: `Sân 5A`, `Sân 5B`, `Sân 7A`.
* Customer names: `Nguyễn Minh Tuấn`, `Trần Quốc Huy`, `Lê Hoàng Nam`.
* Services: `Thuê bóng`, `Áo phân đội`, `Nước suối`, `Thuê trọng tài`.
* Booking codes: `BK-20260725-001`.
* Prices use realistic Vietnamese đồng values.
* Phone numbers use valid-looking Vietnamese formats but must be clearly fictional development data.

### Public Website Rules

The public website must prioritize this journey:

`Chọn sân → Chọn ngày → Chọn giờ → Thêm dịch vụ → Nhập thông tin → Xác nhận`

Requirements:

* The primary action is `Đặt sân ngay`.
* Display price, location, field type and availability clearly.
* Do not force guests to create an account.
* On mobile, booking actions must remain easy to reach.
* Use a simple time-slot selector for customers.
* Do not expose the internal FullCalendar interface to customers.
* The public header must not contain an `Admin Login` link.

### Admin Interface Rules

The admin interface prioritizes operational speed over marketing appearance.

Requirements:

* Use a persistent desktop sidebar.
* Use a mobile drawer on narrow screens.
* Keep data density moderate.
* Put the most common actions close to the relevant data.
* Use filters for date, field, booking status and payment status.
* Use status badges with both text and color.
* The Owner and Staff interfaces share one design system.
* Hide unauthorized navigation items, but still enforce authorization in the backend.
* The schedule is the main operational screen for Staff.
* Owner financial data must not appear to Staff without permission.

### Required Booking Labels

Map internal values to Vietnamese labels:

* `PendingPayment` → `Chờ thanh toán`
* `Confirmed` → `Đã xác nhận`
* `CheckedIn` → `Khách đã đến`
* `InProgress` → `Đang sử dụng`
* `Completed` → `Đã hoàn thành`
* `Cancelled` → `Đã hủy`
* `NoShow` → `Khách không đến`
* `Expired` → `Đã hết hạn`
* `Unpaid` → `Chưa thanh toán`
* `PartiallyPaid` → `Đã thanh toán một phần`
* `Paid` → `Đã thanh toán đủ`
* `RefundPending` → `Đang chờ hoàn tiền`
* `Refunded` → `Đã hoàn tiền`
* `Failed` → `Thanh toán thất bại`

### UI Implementation Rules

* Reuse shared Razor partials, View Components and design tokens.
* Do not duplicate navbar, sidebar, form field or status-badge markup.
* Prefer Preline components, but adapt them to the project design system.
* Do not copy an entire template without removing irrelevant sections.
* Use Heroicons consistently.
* All forms require labels; placeholders must not replace labels.
* Every data page must define loading, empty, validation, success and error states.
* Destructive actions require confirmation.
* Every interactive element must have visible hover, focus and disabled states.
* Keyboard focus must be visible.
* Maintain usable color contrast.

### Visual Verification

For every new or substantially changed page:

1. Start the application.
2. Open the route in a browser.
3. Verify desktop at approximately 1440×900.
4. Verify mobile at approximately 390×844.
5. Check browser console errors.
6. Check horizontal overflow.
7. Check Vietnamese text and diacritics.
8. Check loading, empty and error states when relevant.
9. Capture screenshots.
10. Iterate when visible problems remain.

A page is not complete solely because it compiles.
