$ErrorActionPreference = 'Stop'

Push-Location $PSScriptRoot
try {
    Write-Host '========================================' -ForegroundColor Cyan
    Write-Host '  Khoi chay G54-Queue' -ForegroundColor Cyan
    Write-Host '========================================' -ForegroundColor Cyan
    Write-Host ''

    docker info *>$null
    if ($LASTEXITCODE -ne 0) {
        Write-Host '[LOI] Docker chua chay. Hay mo Docker Desktop roi thu lai!' -ForegroundColor Red
        exit 1
    }

    Write-Host '[1/2] Khoi tao cau hinh (.env) va build/chay Docker...' -ForegroundColor Yellow
    . (Join-Path $PSScriptRoot 'setup.ps1')

    docker compose up --build -d
    if ($LASTEXITCODE -ne 0) {
        Write-Host '[LOI] Khong the khoi chay G54-Queue.' -ForegroundColor Red
        exit $LASTEXITCODE
    }

    Write-Host ''
    Write-Host '[2/2] G54-Queue da chay thanh cong!' -ForegroundColor Green
    Write-Host '  - Kiosk lay so : http://localhost:5480'
    Write-Host '  - Bang goi so  : http://localhost:5480/board'
    Write-Host '  - Danh gia     : http://localhost:5480/rating/1 (den /4)'
    Write-Host ''

    Start-Process 'http://localhost:5480'
} finally {
    Pop-Location
}
