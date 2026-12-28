param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^football_booking_s04_demo_fresh[0-9]+$')]
    [string]$DatabaseName
)

$ErrorActionPreference = 'Stop'
$source = [Environment]::GetEnvironmentVariable('FOOTBALLBOOKING_TEST_CONNECTION', 'User')
$connection = [System.Data.Common.DbConnectionStringBuilder]::new()
$connection.set_ConnectionString($source)
if ($connection['server'] -notin @('localhost','127.0.0.1') -or $connection['database'] -ne 'football_booking_gd0_test') {
    throw 'Chỉ được kiểm tra migration trên MySQL demo cục bộ đã xác nhận.'
}
$connection['database'] = $DatabaseName
$previous = [Environment]::GetEnvironmentVariable('FOOTBALLBOOKING_CONNECTION_STRING', 'Process')
try {
    # ApplicationDbContextFactory uses this variable at design time.
    $env:FOOTBALLBOOKING_CONNECTION_STRING = $connection.ConnectionString
    $output = & dotnet ef database update --project src/FootballBooking.Infrastructure --startup-project src/FootballBooking.Web --configuration Release --no-build 2>&1
    if ($LASTEXITCODE -ne 0) {
        $safe = ($output -join "`n").Replace($connection.ConnectionString, '[đã ẩn]').Replace([string]$connection['password'], '[đã ẩn]')
        throw "Kiểm tra migration demo thất bại. $safe"
    }
    Write-Output 'EF migration demo: PASS'
}
finally {
    [Environment]::SetEnvironmentVariable('FOOTBALLBOOKING_CONNECTION_STRING', $previous, 'Process')
}
