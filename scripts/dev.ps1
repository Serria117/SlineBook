<#
.SYNOPSIS
    SlineBook developer menu: build, run, test, EF Core migrations, publish.

.DESCRIPTION
    Run without arguments for the interactive menu, or pass an action name to run it directly:
        ./scripts/dev.ps1                # menu
        ./scripts/dev.ps1 build
        ./scripts/dev.ps1 test-all
        ./scripts/dev.ps1 publish
    Requires PowerShell 7 (pwsh) and the .NET 10 SDK.
#>
param(
    [Parameter(Position = 0)]
    [string]$Action
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Solution = Join-Path $Root 'SlineBook.sln'
$DesktopProject = Join-Path $Root 'src/SlineBook.Desktop/SlineBook.Desktop.csproj'
$InfraProject = Join-Path $Root 'src/SlineBook.Infrastructure/SlineBook.Infrastructure.csproj'
$Artifacts = Join-Path $Root 'artifacts'

$Contexts = @{
    'master'  = @{ Name = 'MasterDbContext';  Output = 'Persistence/Master/Migrations';    Label = 'sline_master' }
    'dataset' = @{ Name = 'CompanyDbContext'; Output = 'Persistence/DatasetDb/Migrations'; Label = 'sline_c_* (bộ dữ liệu)' }
}

function Write-Title([string]$text) {
    Write-Host ''
    Write-Host "== $text ==" -ForegroundColor Cyan
}

function Invoke-Step([string]$title, [scriptblock]$block) {
    Write-Title $title
    $sw = [Diagnostics.Stopwatch]::StartNew()
    & $block
    if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) {
        Write-Host "Thất bại (mã $LASTEXITCODE)." -ForegroundColor Red
        $script:LastFailed = $true
    }
    else {
        Write-Host ("Xong trong {0:0.0}s." -f $sw.Elapsed.TotalSeconds) -ForegroundColor Green
        $script:LastFailed = $false
    }
}

function Use-TestDatabase {
    # The setup script stores the connection string at User level; new shells see it, this one may not.
    if (-not $env:SLINEBOOK_TEST_PG) {
        $env:SLINEBOOK_TEST_PG = [Environment]::GetEnvironmentVariable('SLINEBOOK_TEST_PG', 'User')
    }
    if (-not $env:SLINEBOOK_TEST_PG) {
        Write-Host 'Chưa đặt SLINEBOOK_TEST_PG: các test PostgreSQL sẽ bị bỏ qua. Chạy mục "Thiết lập PostgreSQL" trước.' -ForegroundColor Yellow
    }
}

function Select-Context {
    Write-Host '  1) master  – sline_master'
    Write-Host '  2) dataset – sline_c_* (bộ dữ liệu)'
    switch (Read-Host 'Chọn CSDL (1/2)') {
        '1' { return $Contexts['master'] }
        '2' { return $Contexts['dataset'] }
        default { Write-Host 'Lựa chọn không hợp lệ.' -ForegroundColor Yellow; return $null }
    }
}

function Invoke-Ef([string[]]$efArgs) {
    Push-Location $Root
    try {
        dotnet tool restore | Out-Null
        dotnet ef @efArgs --project $InfraProject --startup-project $InfraProject
    }
    finally { Pop-Location }
}

$Actions = [ordered]@{
    'build' = @{ Label = 'Build (Debug)'; Run = {
            Invoke-Step 'Build' { dotnet build $Solution -c Debug }
        } }
    'build-release' = @{ Label = 'Build (Release, cảnh báo = lỗi)'; Run = {
            Invoke-Step 'Build Release' { dotnet build $Solution -c Release -warnaserror }
        } }
    'run' = @{ Label = 'Chạy ứng dụng'; Run = {
            Invoke-Step 'Run SlineBook' { dotnet run --project $DesktopProject }
        } }
    'test' = @{ Label = 'Test nhanh (bỏ qua test PostgreSQL)'; Run = {
            $saved = $env:SLINEBOOK_TEST_PG
            $env:SLINEBOOK_TEST_PG = $null
            try { Invoke-Step 'Unit tests' { dotnet test --solution $Solution } }
            finally { $env:SLINEBOOK_TEST_PG = $saved }
        } }
    'test-all' = @{ Label = 'Test đầy đủ (gồm PostgreSQL)'; Run = {
            Use-TestDatabase
            Invoke-Step 'All tests' { dotnet test --solution $Solution }
        } }
    'migration-add' = @{ Label = 'Migration: thêm mới'; Run = {
            $ctx = Select-Context; if (-not $ctx) { return }
            $name = Read-Host 'Tên migration (PascalCase, ví dụ AddPartnerTables)'
            if (-not $name) { return }
            Invoke-Step "Add migration $name ($($ctx.Label))" { Invoke-Ef @('migrations', 'add', $name, '--context', $ctx.Name, '--output-dir', $ctx.Output) }
        } }
    'migration-list' = @{ Label = 'Migration: liệt kê'; Run = {
            foreach ($ctx in $Contexts.Values) {
                Invoke-Step "Migrations – $($ctx.Label)" { Invoke-Ef @('migrations', 'list', '--context', $ctx.Name, '--no-connect') }
            }
        } }
    'migration-remove' = @{ Label = 'Migration: xóa migration cuối (chưa áp dụng)'; Run = {
            $ctx = Select-Context; if (-not $ctx) { return }
            Invoke-Step "Remove last migration ($($ctx.Label))" { Invoke-Ef @('migrations', 'remove', '--context', $ctx.Name, '--force') }
        } }
    'migration-script' = @{ Label = 'Migration: xuất script SQL (idempotent)'; Run = {
            $ctx = Select-Context; if (-not $ctx) { return }
            New-Item -ItemType Directory -Force (Join-Path $Artifacts 'sql') | Out-Null
            $file = Join-Path $Artifacts "sql/$($ctx.Name).sql"
            Invoke-Step "SQL script → $file" { Invoke-Ef @('migrations', 'script', '--idempotent', '--context', $ctx.Name, '--output', $file) }
        } }
    'publish' = @{ Label = 'Publish bản chạy Windows x64 (self-contained)'; Run = {
            $out = Join-Path $Artifacts 'publish/win-x64'
            Invoke-Step "Publish → $out" {
                dotnet publish $DesktopProject -c Release -r win-x64 --self-contained true -o $out -p:PublishReadyToRun=true
            }
            if (-not $script:LastFailed) { Write-Host "Chạy: $out\SlineBook.exe" }
        } }
    'clean' = @{ Label = 'Clean (xóa bin/obj và artifacts)'; Run = {
            Invoke-Step 'Clean' {
                Get-ChildItem $Root -Recurse -Directory -Include bin, obj -ErrorAction SilentlyContinue |
                    Where-Object { $_.FullName -notmatch '\\\.git\\' } |
                    Remove-Item -Recurse -Force
                if (Test-Path $Artifacts) { Remove-Item $Artifacts -Recurse -Force }
            }
        } }
    'logs' = @{ Label = 'Mở thư mục log'; Run = {
            $logs = Join-Path $env:LOCALAPPDATA 'SlineBook\logs'
            New-Item -ItemType Directory -Force $logs | Out-Null
            Invoke-Item $logs
        } }
    'dev-setup' = @{ Label = 'Chuẩn bị dữ liệu test: sline_master + tài khoản admin (ghi login.json)'; Run = {
            Use-TestDatabase
            $tool = Join-Path $Root 'tools/SlineBook.DevTool/SlineBook.DevTool.csproj'
            Invoke-Step 'Dev setup' { dotnet run --project $tool -- setup (Join-Path $Root 'login.json') }
        } }
    'setup-pg' = @{ Label = 'Thiết lập PostgreSQL cho dev/test (role + SLINEBOOK_TEST_PG)'; Run = {
            & (Join-Path $PSScriptRoot 'setup-dev-postgres.ps1')
        } }
}

function Show-Menu {
    while ($true) {
        Write-Host ''
        Write-Host 'SlineBook – menu phát triển' -ForegroundColor Cyan
        $keys = @($Actions.Keys)
        for ($i = 0; $i -lt $keys.Count; $i++) {
            Write-Host ("  {0,2}) {1}" -f ($i + 1), $Actions[$keys[$i]].Label)
        }
        Write-Host '   0) Thoát'
        $choice = Read-Host 'Chọn'
        if ($choice -eq '0' -or $choice -eq '') { return }
        $index = 0
        if ([int]::TryParse($choice, [ref]$index) -and $index -ge 1 -and $index -le $keys.Count) {
            try { & $Actions[$keys[$index - 1]].Run }
            catch { Write-Host $_.Exception.Message -ForegroundColor Red }
        }
        else {
            Write-Host 'Lựa chọn không hợp lệ.' -ForegroundColor Yellow
        }
    }
}

if ($Action) {
    if (-not $Actions.Contains($Action)) {
        Write-Host "Không có lệnh '$Action'. Các lệnh: $($Actions.Keys -join ', ')" -ForegroundColor Red
        exit 1
    }
    & $Actions[$Action].Run
    if ($script:LastFailed) { exit 1 }
}
else {
    Show-Menu
}
