param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^football_booking(_s04_demo_[a-z0-9_]+)?$')]
    [string]$DatabaseName,
    [switch]$ConfirmDemoTarget
)

$ErrorActionPreference = 'Stop'
if ($DatabaseName -eq 'football_booking' -and !$ConfirmDemoTarget) {
    throw 'Cần truyền -ConfirmDemoTarget khi cấp tài khoản S04 vào database gốc football_booking.'
}
$source = [Environment]::GetEnvironmentVariable('FOOTBALLBOOKING_TEST_CONNECTION', 'Process')
if (!$source) { $source = [Environment]::GetEnvironmentVariable('FOOTBALLBOOKING_TEST_CONNECTION', 'User') }
if (!$source) { throw 'Thiếu kết nối MySQL kiểm thử cục bộ.' }
$connection = New-Object System.Data.Common.DbConnectionStringBuilder
$connection.set_ConnectionString($source)
if ($connection['server'] -notin @('localhost', '127.0.0.1') -or $connection['database'] -ne 'football_booking_gd0_test') {
    throw 'Chỉ được dùng cấu hình MySQL kiểm thử cục bộ đã xác nhận.'
}
$connection['database'] = $DatabaseName
$vault = Join-Path $env:LOCALAPPDATA 'FootballBooking\s04-demo-credentials.dpapi.json'
$keys = @('customer01','customer02','customer03','customer04','customer05','staff01','staff02')
if (!(Test-Path -LiteralPath $vault)) {
    New-Item -ItemType Directory -Path (Split-Path $vault) -Force | Out-Null
    $encrypted = @{}
    foreach ($key in $keys) {
        $password = 'Aa1!' + [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
        $encrypted[$key] = ConvertFrom-SecureString (ConvertTo-SecureString $password -AsPlainText -Force)
        $password = $null
    }
    $encrypted | ConvertTo-Json | Set-Content -LiteralPath $vault -Encoding utf8
}
$saved = Get-Content -LiteralPath $vault -Raw | ConvertFrom-Json
try {
    foreach ($key in $keys) {
        $prop = $saved.PSObject.Properties[$key]
        if (!$prop -or !$prop.Value) { throw 'Tệp bảo vệ thiếu mật khẩu thử nghiệm.' }
        $secure = ConvertTo-SecureString $prop.Value
        $envName = "S04Demo__Passwords__$key"
        [Environment]::SetEnvironmentVariable($envName, [Net.NetworkCredential]::new('', $secure).Password, 'Process')
    }
    Remove-Item Env:DB_HOST -ErrorAction SilentlyContinue
    $env:ConnectionStrings__DefaultConnection = $connection.ConnectionString
    $env:S04Demo__ExpectedDatabase = $DatabaseName
    $env:S04Demo__AllowIsolatedTarget = 'true'
    $env:S04Demo__ConfirmDemoTarget = if ($ConfirmDemoTarget) { 'true' } else { 'false' }
    $env:S04Demo__AllowRemote = 'false'
    $env:SEED_OWNER_ON_STARTUP = 'false'
    $env:SEED_FIELDS_ON_STARTUP = 'false'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
    $dll = Join-Path $root 'src\FootballBooking.Web\bin\Release\net10.0\FootballBooking.Web.dll'
    if (!(Test-Path -LiteralPath $dll)) { throw 'Hãy build Release trước khi cấp tài khoản.' }
    & dotnet $dll --s04-provision-demo
    if ($LASTEXITCODE -ne 0) { throw 'Cấp tài khoản demo thất bại.' }
    Write-Output 'Đã cấp hoặc xác minh tài khoản. Mật khẩu được bảo vệ bằng DPAPI của Windows User.'
}
finally {
    foreach ($key in $keys) { [Environment]::SetEnvironmentVariable("S04Demo__Passwords__$key", $null, 'Process') }
    Remove-Item Env:ConnectionStrings__DefaultConnection -ErrorAction SilentlyContinue
}
