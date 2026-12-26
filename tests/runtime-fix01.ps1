# Local acceptance only. The password is entered securely and kept in memory.
# The integration suite resets football_booking_gd0_test. The UI database must
# be new, so an existing database can never be reseeded by this script.
param([switch]$BrowserOnly, [switch]$ReuseUiFixture, [switch]$CalendarOnly, [switch]$SkipBrowser)
$ErrorActionPreference = 'Stop'
$secure = Read-Host 'Mật khẩu MySQL local' -AsSecureString
$pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
$password = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
$evidence = 'Evidence/FIX-UI-08-10/Fix01'
$created = $false
function Save-SafeLog($lines, $file) {
    $lines | ForEach-Object {
        ([string]$_).Replace($password, '[redacted]').Replace($env:FOOTBALLBOOKING_TEST_CONNECTION, '[redacted connection]')
    } | Set-Content -Encoding utf8 $file
}
try {
    New-Item -ItemType Directory -Force "$evidence/Screenshots/After" | Out-Null
    $connection = [System.Data.Common.DbConnectionStringBuilder]::new()
    $connection.set_ConnectionString("Server=127.0.0.1;Port=3306;Database=football_booking_gd0_test;User=root;SslMode=Preferred")
    $connection.set_Item('password', $password)
    $env:FOOTBALLBOOKING_TEST_CONNECTION = $connection.get_ConnectionString()
    if (-not $BrowserOnly) {
    $lines = @(& dotnet build --no-restore -m:1 --disable-build-servers 2>&1)
    $buildCode = $LASTEXITCODE
    Save-SafeLog $lines "$evidence/BUILD.log"
    "Solution build exit $buildCode"
    if ($buildCode -ne 0) { exit $buildCode }
    $lines = @(& npm run build 2>&1)
    $frontendCode = $LASTEXITCODE
    $lines | ForEach-Object { ([string]$_).Replace($password, '[redacted]') } | Add-Content -Encoding utf8 "$evidence/BUILD.log"
    "Frontend build exit $frontendCode"
    # Keep the checked-in assets readable, matching the repository's existing bundles.
    & ./node_modules/.bin/tailwindcss.cmd -i ./src/FootballBooking.Web/Styles/input.css -o ./src/FootballBooking.Web/wwwroot/css/site.css 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Readable CSS build failed.' }
    & ./node_modules/.bin/esbuild.cmd ./src/FootballBooking.Web/Scripts/site.js ./src/FootballBooking.Web/Scripts/admin-schedule.js ./src/FootballBooking.Web/Scripts/admin-reports.js ./src/FootballBooking.Web/Scripts/lan-demo-qr.js --bundle --format=iife --outdir=./src/FootballBooking.Web/wwwroot/js 2>&1 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Readable JavaScript build failed.' }
    foreach ($name in 'site', 'lan-demo-qr') {
        Add-Content -Encoding utf8 "src/FootballBooking.Web/wwwroot/js/$name.js" "//# sourceMappingURL=$name.js.map"
    }
    $lines = @(& dotnet build --no-restore -m:1 --disable-build-servers 2>&1)
    $finalBuildCode = $LASTEXITCODE
    $lines | ForEach-Object { ([string]$_).Replace($password, '[redacted]') } | Add-Content -Encoding utf8 "$evidence/BUILD.log"
    if ($finalBuildCode -ne 0) { exit $finalBuildCode }
    $lines = @(& node --test tests/ui-booking.test.cjs tests/ui-display.test.cjs 2>&1)
    $jsCode = $LASTEXITCODE
    Save-SafeLog $lines "$evidence/JS_GREEN.log"
    "Node tests exit $jsCode"
    $lines = @(& dotnet test --no-build -m:1 2>&1)
    $testCode = $LASTEXITCODE
    Save-SafeLog $lines "$evidence/REGRESSION.log"
    "Full regression exit $testCode"
    $lines | Where-Object { $_ -match 'Passed!|Failed!' } | ForEach-Object { $_ }
    $lines = @(& dotnet test --no-build -m:1 --filter 'FullyQualifiedName~Schedule_ExplicitExpiredFilter|FullyQualifiedName~Promotion_form_round_trips_business_time_to_utc|FullyQualifiedName~MySqlWriteLock_Serializes|FullyQualifiedName~ConcurrentBookings_SameFieldAndDate' --logger 'console;verbosity=normal' 2>&1)
    $targetedCode = $LASTEXITCODE
    Save-SafeLog $lines "$evidence/TEST_GREEN.log"
    if ($targetedCode -ne 0) { throw 'Targeted regression tests failed.' }
    }
    if ($SkipBrowser) {
        if ($buildCode -ne 0 -or $finalBuildCode -ne 0 -or $frontendCode -ne 0 -or $jsCode -ne 0 -or $testCode -ne 0) { exit 1 }
        exit 0
    }

    # No existing database is dropped or reseeded.
    $env:MYSQL_PWD = $password
    if (-not $BrowserOnly -and -not $ReuseUiFixture) {
    $result = @(& mysql --protocol=TCP --host=127.0.0.1 --port=3306 --user=root --batch --skip-column-names --execute="CREATE DATABASE football_booking_ui_fix01 CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci" 2>&1)
    if ($LASTEXITCODE -ne 0) { throw 'Could not create a fresh isolated UI database. Existing databases were left untouched.' }
    $created = $true
    $connection.set_Item('database', 'football_booking_ui_fix01')
    $env:ConnectionStrings__DefaultConnection = $connection.get_ConnectionString()
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:SeedOwner__Email = 'ui-fix01@example.test'
    $env:SeedOwner__Password = 'Ui1!' + [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
    $env:UI_TEST_EMAIL = $env:SeedOwner__Email
    $env:UI_TEST_PASSWORD = $env:SeedOwner__Password
    $web = (Resolve-Path 'src/FootballBooking.Web').Path
    Push-Location $web
    try {
        $lines = @(& dotnet "$web/bin/Debug/net10.0/FootballBooking.Web.dll" --seed-development-data 2>&1)
        $seedCode = $LASTEXITCODE
    } finally { Pop-Location }
    if ($seedCode -ne 0) { throw 'Development fixture seeding failed.' }
    $sql = "INSERT INTO FieldBlocks (Id,FieldId,BlockDate,StartMinute,EndMinute,BlockType,Reason,CreatedByUserId,CreatedAtUtc) SELECT UUID(),f.Id,'2026-07-26',1320,1380,0,'Bảo trì kiểm thử',u.Id,UTC_TIMESTAMP(6) FROM Fields f CROSS JOIN AspNetUsers u WHERE f.Code='F5A' AND u.Email='ui-fix01@example.test' LIMIT 1"
    $result = @(& mysql --protocol=TCP --host=127.0.0.1 --port=3306 --user=root --database=football_booking_ui_fix01 --default-character-set=utf8mb4 --batch --execute=$sql 2>&1)
    if ($LASTEXITCODE -ne 0) { throw 'Field block fixture creation failed.' }
    } else {
        $result = @(& mysql --protocol=TCP --host=127.0.0.1 --port=3306 --user=root --database=football_booking_ui_fix01 --batch --skip-column-names --execute="SELECT COUNT(*) FROM Bookings WHERE BookingCode='FB-20260726-001'" 2>&1)
        if ($LASTEXITCODE -ne 0 -or $result[-1] -ne '1') { throw 'Existing isolated UI fixture was not found.' }
        $connection.set_Item('database', 'football_booking_ui_fix01')
        $env:ConnectionStrings__DefaultConnection = $connection.get_ConnectionString()
        $env:ASPNETCORE_ENVIRONMENT = 'Development'
        $env:SeedOwner__Email = 'ui' + [Guid]::NewGuid().ToString('N').Substring(0, 6) + '@t.test'
        $env:SeedOwner__Password = 'Ui1!' + [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
        $env:UI_TEST_EMAIL = $env:SeedOwner__Email
        $env:UI_TEST_PASSWORD = $env:SeedOwner__Password
        if ($BrowserOnly) { $testCode = $frontendCode = $jsCode = 0 }
    }
    $fixtureSql = "INSERT INTO PaymentAttempts (Id,BookingId,Method,Amount,RequestCode,Status,ExpiresAtUtc,CreatedAtUtc,UpdatedAtUtc) SELECT UUID(),b.Id,x.Method,50000,x.Code,x.State,DATE_ADD(UTC_TIMESTAMP(6),INTERVAL 30 MINUTE),UTC_TIMESTAMP(6),UTC_TIMESTAMP(6) FROM Bookings b CROSS JOIN (SELECT 5 Method,'UI-FIX01-VIETQR' Code,1 State UNION ALL SELECT 6,'UI-FIX01-MOMO',1 UNION ALL SELECT 2,'UI-FIX01-BANK',5) x WHERE b.BookingCode='FB-20260726-001' AND NOT EXISTS (SELECT 1 FROM PaymentAttempts p WHERE p.RequestCode=x.Code)"
    $result = @(& mysql --protocol=TCP --host=127.0.0.1 --port=3306 --user=root --database=football_booking_ui_fix01 --batch --execute=$fixtureSql 2>&1)
    if ($LASTEXITCODE -ne 0) { throw 'Payment display fixture creation failed.' }
    $env:CHROME_PATH = 'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
    Remove-Item Env:UI_TEST_PUBLIC_ONLY -ErrorAction SilentlyContinue
    if ($CalendarOnly) { $env:UI_TEST_CALENDAR_ONLY = '1' }
    $lines = @(& node tests/runtime-fix01.cjs 2>&1)
    $browserCode = $LASTEXITCODE
    Save-SafeLog $lines "$evidence/BROWSER.log"
    "Browser exit $browserCode"
    if ($testCode -ne 0 -or $frontendCode -ne 0 -or $jsCode -ne 0 -or $browserCode -ne 0) { exit 1 }
} finally {
    Remove-Item Env:MYSQL_PWD,Env:FOOTBALLBOOKING_TEST_CONNECTION,Env:ConnectionStrings__DefaultConnection,Env:SeedOwner__Password,Env:UI_TEST_PASSWORD,Env:UI_TEST_CALENDAR_ONLY -ErrorAction SilentlyContinue
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
    $password = $null
}
