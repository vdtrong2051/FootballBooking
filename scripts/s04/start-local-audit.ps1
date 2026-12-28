param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('football_booking_s04_demo_a','football_booking_s04_demo_fresh','football_booking_s04_demo_fresh2','football_booking_s04_demo_fresh3','football_booking_s04_demo_fresh4','football_booking_s04_demo_fresh5')]
    [string]$DatabaseName,
    [Parameter(Mandatory = $true)]
    [ValidateSet(5148, 5149)]
    [int]$Port
)

$ErrorActionPreference = 'Stop'
$source = [Environment]::GetEnvironmentVariable('FOOTBALLBOOKING_TEST_CONNECTION', 'User')
$connection = New-Object System.Data.Common.DbConnectionStringBuilder
$connection.set_ConnectionString($source)
if ($connection['server'] -notin @('localhost','127.0.0.1') -or $connection['database'] -ne 'football_booking_gd0_test') {
    throw 'Chỉ được mở ứng dụng trên MySQL demo cục bộ.'
}
$connection['database'] = $DatabaseName
$vault = Join-Path $env:LOCALAPPDATA 'FootballBooking\s04-runtime-credentials.dpapi.json'
if (!(Test-Path -LiteralPath $vault)) {
    New-Item -ItemType Directory -Path (Split-Path $vault) -Force | Out-Null
    $secret = @{}
    foreach ($key in @('owner','access')) {
        $value = 'Aa1!' + [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
        $secret[$key] = ConvertFrom-SecureString (ConvertTo-SecureString $value -AsPlainText -Force)
        $value = $null
    }
    $secret | ConvertTo-Json | Set-Content -LiteralPath $vault -Encoding utf8
}
$saved = Get-Content -LiteralPath $vault -Raw | ConvertFrom-Json -AsHashtable
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$web = Join-Path $root 'src\FootballBooking.Web'
$dll = Join-Path $web 'bin\Release\net10.0\FootballBooking.Web.dll'
$logRoot = Join-Path $env:TEMP "football-s04-runtime-$Port"
New-Item -ItemType Directory -Path $logRoot -Force | Out-Null
try {
    Remove-Item Env:DB_HOST -ErrorAction SilentlyContinue
    $env:ConnectionStrings__DefaultConnection = $connection.ConnectionString
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:ASPNETCORE_URLS = "http://127.0.0.1:$Port"
    $env:SEED_OWNER_ON_STARTUP = 'true'
    $env:SEED_FIELDS_ON_STARTUP = 'false'
    $env:SeedOwner__Email = 's04.owner@example.com'
    $env:SeedOwner__FullName = 'Chủ sân kiểm thử S04'
    $env:SeedOwner__Password = [Net.NetworkCredential]::new('', (ConvertTo-SecureString $saved.owner)).Password
    $env:Sms__Provider = 'DemoAlert'
    $env:Sms__AllowDemoOtp = 'true'
    $env:Sms__IsRealProduction = 'false'
    $env:Sms__DemoAccessKey = [Net.NetworkCredential]::new('', (ConvertTo-SecureString $saved.access)).Password
    $env:Sms__DemoDatabaseName = $DatabaseName
    $env:BookingPolicy__LateCancellationFeePercent = '10'
    $env:Payments__EnableRealBankQr = 'false'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $app = Start-Process -FilePath dotnet -ArgumentList @($dll) -WorkingDirectory $web -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $logRoot 'app.out.log') -RedirectStandardError (Join-Path $logRoot 'app.err.log')
    Write-Output "App PID=$($app.Id), port=$Port, database=$DatabaseName"
}
finally {
    Remove-Item Env:SeedOwner__Password,Env:Sms__DemoAccessKey,Env:ConnectionStrings__DefaultConnection -ErrorAction SilentlyContinue
}
