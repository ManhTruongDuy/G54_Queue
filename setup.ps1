# Generate local development configuration only on first run.
$ErrorActionPreference = 'Stop'
$settingsPath = Join-Path $PSScriptRoot '.env'
if (!(Test-Path -LiteralPath $settingsPath)) {
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $lines = foreach ($name in 'QUEUE_DB_PASSWORD','QUEUE_SERVICE_KEY','DEVICE_1','DEVICE_2','DEVICE_3','DEVICE_4') {
            $bytes = New-Object byte[] 32
            $rng.GetBytes($bytes)
            "$name=$([BitConverter]::ToString($bytes).Replace('-',''))"
        }
        [IO.File]::WriteAllLines($settingsPath, [string[]]$lines)
    } finally { $rng.Dispose() }
}
$settings = Get-Content -Raw -LiteralPath $settingsPath | ConvertFrom-StringData
$env:Queue__ServiceKey = $settings.QUEUE_SERVICE_KEY
$env:Queue__Origin = 'http://localhost:5480'
$env:Queue__BranchCode = 'CN-HN'
