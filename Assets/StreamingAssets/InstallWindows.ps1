# The running game supplies these as literal arguments, never as script text.
param([string]$Stage, [string]$Root, [string]$Archive, [string]$Digest, [string]$Version, [int]$Game,
      [ValidateSet('zip','xz')][string]$Format = 'zip')
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $Root
# Never write handshake files or clean up through a redirected staging folder.
if (![string]::Equals([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Stage)), $Root, [StringComparison]::OrdinalIgnoreCase) -or
    ([IO.File]::GetAttributes($Stage) -band [IO.FileAttributes]::ReparsePoint) -or
    ([IO.File]::GetAttributes($Root) -band [IO.FileAttributes]::ReparsePoint)) { exit 1 }
$next = Join-Path $Stage 'new'
$backup = Join-Path $Stage 'previous'
$ready = Join-Path $Stage 'ready'
$closing = Join-Path $Stage 'closing'
$progress = Join-Path $Stage 'progress'
$apply = Join-Path $Stage 'apply'
$cancel = Join-Path $Stage 'cancel'
$installed = @()
$saved = @()
$complete = $false
$reason = 'Keep one copy of the game and its matching data folder together, then try again.'
$incompatible = "Game data changed. Download the full update.`nfull"
# DesktopInstall reads the byte count, never the file contents.
function Advance-Step {
    if ([IO.File]::Exists($cancel)) { exit 1 }
    [IO.File]::AppendAllText($progress, '.')
}
# Include hidden entries, but never overwrite or move inside an existing destination.
function Move-GameEntry($from, $to, $name) {
    $entry = Get-Item -LiteralPath (Join-Path $from $name) -Force
    $entry.MoveTo((Join-Path $to $name))
}
try {
    if ([IO.File]::Exists($cancel)) { exit 1 }
    $parent = Get-Process -Id $Game
    # Both layouts share the runtime. Only update a single, known player in this folder.
    $player = $parent.MainModule.FileName
    $exe = $null
    foreach ($title in 'Holdfast','Siltline') {
        $binary = Join-Path $Root "$title.exe"
        $folder = Join-Path $Root "${title}_Data"
        if ([string]::Equals($player, $binary, [StringComparison]::OrdinalIgnoreCase)) {
            if (![IO.File]::Exists($binary) -or ![IO.Directory]::Exists($folder) -or
                ([IO.File]::GetAttributes($binary) -band [IO.FileAttributes]::ReparsePoint) -or
                ([IO.File]::GetAttributes($folder) -band [IO.FileAttributes]::ReparsePoint)) { throw $reason }
            $exe = "$title.exe"
            $data = "${title}_Data"
        } elseif ((Test-Path -LiteralPath $binary) -or (Test-Path -LiteralPath $folder)) { throw $reason }
    }
    if (!$exe) { throw $reason }
    $reason = 'Windows could not install the game. Check disk space and folder permissions.'
    if (![IO.File]::Exists($Archive) -or (Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -ne $Digest) {
        $reason = "File verification failed. Check for updates again.`ncheck"
        throw $reason
    }
    if (Test-Path -LiteralPath $next) { throw 'Staging folder already in use.' }
    Advance-Step
    $preparing = $true
    if ($Format -eq 'xz') {
        [void][IO.Directory]::CreateDirectory($next)
        $tar = Join-Path ([Environment]::SystemDirectory) 'tar.exe'
        # Updater archives keep the original names for older installers.
        $unsupported = "Windows cannot unpack this download. Download the ZIP instead.`nfull"
        if (![IO.File]::Exists($tar)) { $reason = $unsupported; throw $reason }
        & $tar -xf $Archive --strip-components 1 -C $next Siltline
        if ($LASTEXITCODE -ne 0) {
            & $tar -tf $Archive Siltline > $null
            if ($LASTEXITCODE -ne 0) { $reason = $unsupported }
            throw $reason
        }
    } else {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($Archive, $next)
    }
    foreach ($name in @('resources.assets', 'resources.assets.resS')) {
        Advance-Step
        $src = Join-Path $Root "$data\$name"
        $dst = Join-Path $next "Siltline_Data\$name"
        if (![IO.File]::Exists("$dst.reuse")) { continue }
        if ($Format -eq 'xz' -or ![IO.File]::Exists($src) -or
            ((Get-Item -LiteralPath $src -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            $reason = $incompatible
            throw $reason
        }
        if ([IO.File]::Exists("$dst.blocks")) {
            $plan = $base = $pieces = $output = $null
            try {
                $plan = [IO.BinaryReader]::new([IO.File]::OpenRead("$dst.blocks"))
                $base = [IO.File]::OpenRead($src)
                $pieces = [IO.File]::OpenRead("$dst.pieces")
                $output = [IO.File]::Open($dst, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
                $buffer = [byte[]]::new(1MB)
                $left = $plan.ReadUInt64()
                while ($left -gt 0) {
                    $kind = $plan.ReadByte()
                    $at = $plan.ReadInt64()
                    $n = $plan.ReadInt32()
                    if ($kind -gt 1 -or $at -lt 0 -or $n -le 0 -or $n -gt $buffer.Length -or $n -gt $left) { throw [IO.InvalidDataException]::new() }
                    if ([IO.File]::Exists($cancel)) { exit 1 }
                    $source = $base
                    if ($kind) { $source = $pieces }
                    $source.Position = $at
                    if ($source.Read($buffer, 0, $n) -ne $n) { throw [IO.InvalidDataException]::new() }
                    $output.Write($buffer, 0, $n)
                    $left -= $n
                }
                if ($plan.BaseStream.Position -ne $plan.BaseStream.Length) { throw [IO.InvalidDataException]::new() }
            } catch [IO.InvalidDataException], [IO.EndOfStreamException] {
                $reason = $incompatible
                throw
            } finally {
                foreach ($file in @($output, $pieces, $base, $plan)) { if ($null -ne $file) { $file.Dispose() } }
            }
            [IO.File]::Delete("$dst.blocks")
            [IO.File]::Delete("$dst.pieces")
        } else {
            [IO.File]::Copy($src, $dst)
        }
        if ((Get-FileHash -LiteralPath $dst -Algorithm SHA256).Hash -ne [IO.File]::ReadAllText("$dst.reuse")) {
            $reason = $incompatible
            throw $reason
        }
        [IO.File]::Delete("$dst.reuse")
    }
    Advance-Step
    $localError = $reason
    if ($Format -eq 'xz') { $reason = "The game files do not match the release. Download the ZIP instead.`nfull" }
    $dependencies = @($data)
    foreach ($item in (Get-ChildItem -LiteralPath $next -Force)) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected link in update.' }
        if ($item.Name -in @('Siltline.exe','Siltline_Data')) { continue }
        if ($item.PSIsContainer) {
            if ($item.Name -notin @('MonoBleedingEdge','D3D12')) { throw 'Unexpected folder in update.' }
        } elseif ($item.Name -ne 'UnityCrashHandler64.exe' -and $item.Extension -ne '.dll') {
            throw 'Unexpected file in update.'
        }
        $dependencies += $item.Name
    }
    foreach ($file in @('Siltline.exe','Siltline_Data/Managed/Assembly-CSharp.dll','UnityPlayer.dll')) {
        if (![IO.File]::Exists((Join-Path $next $file))) { throw 'Incomplete Windows release.' }
    }
    $runtime = Join-Path $next 'MonoBleedingEdge'
    if (![IO.Directory]::Exists($runtime) -or !(Get-ChildItem -LiteralPath $runtime -File -Force -Recurse | Select-Object -First 1)) {
        throw 'Missing Mono runtime files.'
    }
    $product = (Get-Content -LiteralPath (Join-Path $next 'Siltline_Data/StreamingAssets/version.txt') -Raw).Trim()
    if ($product -ne $Version) { throw 'Game version does not match release.' }
    $reason = $localError
    # Adapt only the verified staged pair. Keep shortcuts, backups and restores on the installed names.
    if ($exe -ne 'Siltline.exe') {
        [IO.File]::Move((Join-Path $next 'Siltline.exe'), (Join-Path $next $exe))
        [IO.Directory]::Move((Join-Path $next 'Siltline_Data'), (Join-Path $next $data))
    }
    foreach ($name in $dependencies) {
        $dest = Join-Path $Root $name
        if (Test-Path -LiteralPath $dest) {
            $existing = Get-Item -LiteralPath $dest -Force
            if (($existing.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                $existing.PSIsContainer -ne [IO.Directory]::Exists((Join-Path $next $name))) { throw $reason }
        }
    }
    if ([IO.File]::Exists($cancel)) { exit 1 }
    [IO.File]::WriteAllText($ready,'')
    $end = [DateTime]::UtcNow.AddSeconds(60)
    while (![IO.File]::Exists($apply)) {
        if ([IO.File]::Exists($cancel)) { exit 1 }
        if ((![IO.File]::Exists($ready) -and ![IO.File]::Exists($closing)) -or $parent.HasExited -or [DateTime]::UtcNow -ge $end) {
            [IO.File]::Delete($ready)
            [IO.File]::Delete($closing)
            if (![IO.File]::Exists($apply)) {
                $reason = 'Installer timed out. Your game is unchanged.'
                throw $reason
            }
            break
        }
        Start-Sleep -Milliseconds 50
    }
    $end = [DateTime]::UtcNow.AddSeconds(60)
    while (!$parent.WaitForExit(200)) {
        if ([IO.File]::Exists($cancel) -or ![IO.File]::Exists($apply)) { exit 1 }
        if ([DateTime]::UtcNow -ge $end) {
            $reason = 'Holdfast did not close. Your game is unchanged.'
            throw $reason
        }
    }
    if ([IO.File]::Exists($cancel) -or ![IO.File]::Exists($apply) -or
        [IO.File]::Exists($ready) -or [IO.File]::Exists($closing)) { exit 1 }
    $swapping = $true
    [void](New-Item -ItemType Directory -Path $backup)
    $preparing = $false
    # A second launch must never see the executable with a mix of old and new files.
    # Only touch names in the release. The game might be in Downloads.
    foreach ($name in @($exe) + $dependencies) {
        if ($name -eq $exe -or (Test-Path -LiteralPath (Join-Path $Root $name))) {
            Move-GameEntry $Root $backup $name
            $saved += $name
        }
    }
    foreach ($name in $dependencies + $exe) {
        Move-GameEntry $next $Root $name
        $installed += $name
    }
    $reason = 'Could not start the update.'
    Start-Process -FilePath (Join-Path $Root $exe) -WorkingDirectory $Root
    $complete = $true
} catch {
    # A full disk must not prevent rollback just because writing the error failed.
    if ($swapping) {
        # If another launch locked the new executable, leave its entire game in place.
        $restored = $true
        try {
            if ($installed -contains $exe -and (Test-Path -LiteralPath (Join-Path $Root $exe))) {
                Move-GameEntry $Root $next $exe
            }
            foreach ($name in $dependencies) {
                try {
                    if ($installed -contains $name -and (Test-Path -LiteralPath (Join-Path $Root $name))) {
                        Move-GameEntry $Root $next $name
                    }
                    if ($saved -contains $name) { Move-GameEntry $backup $Root $name }
                } catch { $restored = $false }
            }
            if ($restored -and $saved -contains $exe) { Move-GameEntry $backup $Root $exe }
        } catch { $restored = $false }
        if ($restored) {
            $preparing = $true
            try {
                Start-Process -FilePath (Join-Path $Root $exe) -WorkingDirectory $Root -ArgumentList '-siltline-update-restored'
            } catch { $reason = "Could not reopen the previous game. Open $exe manually." }
        } else {
            $reason = 'Could not fully restore the game. Unrestored files are in the previous folder.'
        }
    }
    [IO.File]::WriteAllText((Join-Path $Stage 'failed'),$reason)
    exit 1
} finally {
    $ErrorActionPreference = 'SilentlyContinue'
    Remove-Item -LiteralPath $ready,$closing,$progress,$apply -Force
    if ($preparing -and (Test-Path -LiteralPath $next)) {
        Remove-Item -LiteralPath $next -Recurse -Force
    }
    if ($complete) {
        [IO.Directory]::Delete($next)
    } else {
        [IO.File]::WriteAllText((Join-Path $Stage 'finished'),'')
        if ([IO.File]::Exists($cancel)) {
            foreach ($name in @('cancel','finished','failed')) { [IO.File]::Delete((Join-Path $Stage $name)) }
            [IO.Directory]::Delete($Stage)
        }
    }
}
