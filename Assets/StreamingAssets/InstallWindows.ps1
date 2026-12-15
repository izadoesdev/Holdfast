# The running game supplies these as literal arguments, never as script text.
param([string]$Stage, [string]$Root, [string]$Archive, [string]$Digest, [string]$Version, [int]$Game)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $Stage
$next = Join-Path $Stage 'new'
$backup = Join-Path $Stage 'previous'
$installed = @()
try {
    $parent = Get-Process -Id $Game
    if ((Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -ne $Digest) {
        throw 'File verification failed. Download again.'
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path -LiteralPath $next) { throw 'Staging folder already in use.' }
    $preparing = $true
    [IO.Compression.ZipFile]::ExtractToDirectory($Archive, $next)
    foreach ($file in @('Siltline.exe','Siltline_Data/Managed/Assembly-CSharp.dll','MonoBleedingEdge','UnityPlayer.dll')) {
        if (!(Test-Path -LiteralPath (Join-Path $next $file))) { throw 'Incomplete Windows release.' }
    }
    $product = (Get-Content -LiteralPath (Join-Path $next 'Siltline_Data/StreamingAssets/version.txt') -Raw).Trim()
    if ($product -ne $Version) { throw 'Game version does not match release.' }
    $items = Get-ChildItem -LiteralPath $next
    foreach ($item in $items) {
        if ($item.Name -notin @('Siltline.exe','Siltline_Data','MonoBleedingEdge','UnityCrashHandler64.exe','D3D12') -and
            $item.Extension -ne '.dll') { throw 'Unexpected files in update.' }
    }
    [void][IO.Directory]::CreateDirectory($backup)
    [IO.File]::WriteAllText((Join-Path $Stage 'ready'),'')
    $end = [DateTime]::UtcNow.AddSeconds(60)
    while (!(Test-Path -LiteralPath (Join-Path $Stage 'apply')) -or !$parent.HasExited) {
        if ((Test-Path -LiteralPath (Join-Path $Stage 'cancel')) -or [DateTime]::UtcNow -ge $end) { exit 1 }
        Start-Sleep -Milliseconds 200
    }
    $preparing = $false
    # People sometimes extract the ZIP into Downloads. Move only game entries.
    foreach ($item in $items) {
        $dest = Join-Path $Root $item.Name
        if (Test-Path -LiteralPath $dest) { Move-Item -LiteralPath $dest -Destination $backup }
        Move-Item -LiteralPath $item.FullName -Destination $Root
        $installed += $dest
    }
    Start-Process -FilePath (Join-Path $Root 'Siltline.exe') -WorkingDirectory $Root
} catch {
    [IO.File]::WriteAllText((Join-Path $Stage 'failed'),'Windows could not install the game. Check disk space and folder permissions.')
    foreach ($dest in $installed) { Move-Item -LiteralPath $dest -Destination $next }
    if (Test-Path -LiteralPath $backup) { Get-ChildItem -LiteralPath $backup | Move-Item -Destination $Root }
    exit 1
} finally {
    if ($preparing -and (Test-Path -LiteralPath $next)) {
        Remove-Item -LiteralPath $next -Recurse -Force
    }
}
