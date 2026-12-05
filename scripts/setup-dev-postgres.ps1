<#
.SYNOPSIS
    Creates (or resets) the PostgreSQL role used for development and integration tests,
    then stores its connection string in the user-level environment variable SLINEBOOK_TEST_PG.

.DESCRIPTION
    - Generates a random password for the role; the password is never printed or written to the repo.
    - psql asks for the superuser (postgres) password interactively.
    - The role gets LOGIN + CREATEDB (required to provision one database per dataset).

.EXAMPLE
    ./scripts/setup-dev-postgres.ps1
    ./scripts/setup-dev-postgres.ps1 -Role sline_admin -SuperUser postgres -Host localhost -Port 5432
#>
param(
    [string]$Role = 'sline_admin',
    [string]$SuperUser = 'postgres',
    [string]$PgHost = 'localhost',
    [int]$Port = 5432
)

$ErrorActionPreference = 'Stop'

if (-not (Get-Command psql -ErrorAction SilentlyContinue)) {
    throw 'Không tìm thấy psql trong PATH. Hãy thêm thư mục bin của PostgreSQL vào PATH.'
}
if ($Role -notmatch '^[a-z_][a-z0-9_]*$') {
    throw "Tên role không hợp lệ: $Role"
}

# 32-character random password from an unambiguous alphabet (no quotes, so it is safe inside SQL and connection strings).
$alphabet = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789'
$bytes = [System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
$password = -join ($bytes | ForEach-Object { $alphabet[$_ % $alphabet.Length] })

$sql = @"
DO `$`$
BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '$Role') THEN
    ALTER ROLE $Role WITH LOGIN CREATEDB PASSWORD '$password';
  ELSE
    CREATE ROLE $Role WITH LOGIN CREATEDB PASSWORD '$password';
  END IF;
END
`$`$;
"@

Write-Host "Tạo/cập nhật role '$Role' trên ${PgHost}:$Port. psql sẽ hỏi mật khẩu của '$SuperUser'."
# Pass the SQL through stdin so the password does not appear in the process command line.
$sql | psql -h $PgHost -p $Port -U $SuperUser -d postgres -v ON_ERROR_STOP=1 -q
if ($LASTEXITCODE -ne 0) { throw "psql thất bại (mã $LASTEXITCODE)." }

$connectionString = "Host=$PgHost;Port=$Port;Username=$Role;Password=$password"
[Environment]::SetEnvironmentVariable('SLINEBOOK_TEST_PG', $connectionString, 'User')
$env:SLINEBOOK_TEST_PG = $connectionString

Write-Host "Xong. Đã đặt biến SLINEBOOK_TEST_PG (mức User) cho role '$Role'."
Write-Host 'Mở cửa sổ terminal/IDE mới để các tiến trình khác thấy biến này.'
