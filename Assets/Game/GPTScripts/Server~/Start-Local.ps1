$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '../../../../')).Path
$data = Join-Path $project 'Builds/Ecliptic-Server'
$catalog = Join-Path $data 'catalog.json'
if (-not (Test-Path -LiteralPath $catalog)) {
    throw 'Export the chapter rules with Tools > Ecliptic > Player data > Export chapter rules in Unity.'
}

$dotnet = Join-Path $data 'dotnet/dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }
$dotnetVersion = & $dotnet --version
if ($LASTEXITCODE -ne 0 -or $dotnetVersion -notmatch '^(10|[1-9][1-9])\.') {
    throw 'Install the .NET 10 SDK or place a local copy under Builds/Ecliptic-Server/dotnet.'
}

$databaseEnv = Join-Path $data 'database.env'
$tokenPath = Join-Path $data 'client-token.txt'
$playerPath = Join-Path $data 'player-id.txt'
if (-not (Test-Path -LiteralPath $databaseEnv)) {
    $password = [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
    Set-Content -LiteralPath $databaseEnv -Value "ECLIPTIC_POSTGRES_PASSWORD=$password" -Encoding ASCII
}
if (-not (Test-Path -LiteralPath $tokenPath)) {
    Set-Content -LiteralPath $tokenPath -Value ([guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')) -Encoding ASCII
}
if (-not (Test-Path -LiteralPath $playerPath)) {
    Set-Content -LiteralPath $playerPath -Value ([guid]::NewGuid().ToString('D')) -Encoding ASCII
}

docker compose --project-name ecliptic-player-data --file (Join-Path $PSScriptRoot 'compose.yaml') --env-file $databaseEnv up -d --wait
if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL did not start. Check Docker Desktop and local port 55432.' }

$password = (Get-Content -LiteralPath $databaseEnv -Raw).Trim().Split('=', 2)[1]
$env:ECLIPTIC_DEV_TOKEN = (Get-Content -LiteralPath $tokenPath -Raw).Trim()
$env:ECLIPTIC_DEV_PLAYER = (Get-Content -LiteralPath $playerPath -Raw).Trim()
$env:ECLIPTIC_DEV_PORT = '5087'
$env:ECLIPTIC_DB = "Host=127.0.0.1;Port=55432;Database=ecliptic;Username=ecliptic;Password=$password;Timeout=5"
$env:ECLIPTIC_CATALOG = $catalog
& $dotnet run --project (Join-Path $PSScriptRoot 'Ecliptic.PlayerServer.csproj') --no-launch-profile
if ($LASTEXITCODE -ne 0) { throw 'Ecliptic Player Server exited with an error.' }
