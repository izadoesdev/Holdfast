# The running game supplies these as literal arguments, never as script text.
param([string]$Stage, [string]$Root, [string]$Archive, [string]$Digest, [string]$Version, [int]$Game)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $Root
$next = Join-Path $Stage 'new'
$backup = Join-Path $Stage 'previous'
$ready = Join-Path $Stage 'ready'
$apply = Join-Path $Stage 'apply'
$cancel = Join-Path $Stage 'cancel'
$installed = @()
$complete = $false
$reason = 'File verification failed. Check for updates again.'
try {
    $parent = Get-Process -Id $Game
    if ((Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -ne $Digest) {
        throw $reason
    }
    $reason = 'Windows could not install the game. Check disk space and folder permissions.'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path -LiteralPath $next) { throw 'Staging folder already in use.' }
    $preparing = $true
    [IO.Compression.ZipFile]::ExtractToDirectory($Archive, $next)
    foreach ($name in @('resources.assets', 'resources.assets.resS')) {
        $src = Join-Path $Root "Siltline_Data\$name"
        $dst = Join-Path $next "Siltline_Data\$name"
        if (![IO.File]::Exists("$dst.reuse")) { continue }
        $reason = 'Game data changed. Download the full update.'
        if (![IO.File]::Exists($src) -or ((Get-Item -LiteralPath $src).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw $reason }
        $reason = 'Could not copy game data. Check free disk space.'
        [IO.File]::Copy($src, $dst)
        $reason = 'Game data changed. Download the full update.'
        if ((Get-FileHash -LiteralPath $dst -Algorithm SHA256).Hash -ne [IO.File]::ReadAllText("$dst.reuse")) { throw $reason }
        [IO.File]::Delete("$dst.reuse")
        if ([IO.File]::Exists($cancel)) { exit 1 }
    }
    $reason = 'Windows could not install the game. Check disk space and folder permissions.'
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
    [IO.File]::WriteAllText($ready,'')
    $end = [DateTime]::UtcNow.AddSeconds(60)
    while (![IO.File]::Exists($apply)) {
        if ([IO.File]::Exists($cancel)) { exit 1 }
        if ($parent.HasExited -or [DateTime]::UtcNow -ge $end) {
            [IO.File]::Delete($ready)
            if (![IO.File]::Exists($apply)) {
                $reason = 'Installer timed out. Your game is unchanged.'
                throw $reason
            }
            break
        }
        Start-Sleep -Milliseconds 200
    }
    $end = [DateTime]::UtcNow.AddSeconds(60)
    while (!$parent.HasExited) {
        if ([IO.File]::Exists($cancel) -or [DateTime]::UtcNow -ge $end) { exit 1 }
        Start-Sleep -Milliseconds 200
    }
    if ([IO.File]::Exists($cancel)) { exit 1 }
    [void][IO.Directory]::CreateDirectory($backup)
    $preparing = $false
    $swapping = $true
    # People sometimes extract the ZIP into Downloads. Move only game entries.
    foreach ($item in $items) {
        $dest = Join-Path $Root $item.Name
        if (Test-Path -LiteralPath $dest) { Move-Item -LiteralPath $dest -Destination $backup }
        Move-Item -LiteralPath $item.FullName -Destination $Root
        $installed += $dest
    }
    Start-Process -FilePath (Join-Path $Root 'Siltline.exe') -WorkingDirectory $Root
    $complete = $true
} catch {
    # A full disk must not prevent rollback just because writing the error failed.
    foreach ($dest in $installed) { Move-Item -LiteralPath $dest -Destination $next }
    if ($swapping) {
        Get-ChildItem -LiteralPath $backup | Move-Item -Destination $Root
        $preparing = $true
    }
    [IO.File]::WriteAllText((Join-Path $Stage 'failed'),$reason)
    exit 1
} finally {
    $ErrorActionPreference = 'SilentlyContinue'
    Remove-Item -LiteralPath $ready -Force
    if ($preparing -and (Test-Path -LiteralPath $next)) {
        Remove-Item -LiteralPath $next -Recurse -Force
    }
    if ($complete) {
        Remove-Item -LiteralPath $apply -Force
        [IO.Directory]::Delete($next)
        if ((Split-Path $Archive -Leaf) -eq 'Siltline-windows.zip' -and
            (Split-Path (Split-Path $Archive -Parent) -Leaf) -eq 'Updates' -and
            (Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -eq $Digest) {
            Remove-Item -LiteralPath $Archive -Force
        }
    } else {
        [IO.File]::WriteAllText((Join-Path $Stage 'finished'),'')
        if ([IO.File]::Exists($cancel)) {
            foreach ($name in @('cancel','finished','failed')) { [IO.File]::Delete((Join-Path $Stage $name)) }
            [IO.Directory]::Delete($Stage)
        }
    }
}
