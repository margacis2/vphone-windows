param(
    [string]$Out = (Join-Path $PSScriptRoot '..\vphone-windows.exe'),
    [switch]$Install
)
$ErrorActionPreference = 'Stop'

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "C# compiler not found at $csc (.NET Framework 4.x x64 required)."
}

$repoIco = Join-Path $PSScriptRoot '..\vphone.ico'
$installedDir = Join-Path $env:LOCALAPPDATA 'Programs\vphone-windows'
$ico = if (Test-Path -LiteralPath $repoIco) { $repoIco } else { Join-Path $installedDir 'vphone.ico' }

$sources = @(
    (Join-Path $PSScriptRoot 'NativeWin32.cs'),
    (Join-Path $PSScriptRoot 'SystemProfiler.cs'),
    (Join-Path $PSScriptRoot 'VphonedClient.cs'),
    (Join-Path $PSScriptRoot 'PhoneShellForm.cs'),
    (Join-Path $PSScriptRoot 'VPhoneLauncher.cs')
)

$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
$cscArgs = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', "/out:$Out")
if (Test-Path -LiteralPath $ico) { $cscArgs += "/win32icon:$ico" }
$cscArgs += @(
    '/r:System.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Web.Extensions.dll',
    '/r:System.Xml.dll'
) + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }
Write-Host "Built: $Out ($((Get-Item $Out).Length) bytes)"

if ($Install) {
    if (-not (Test-Path -LiteralPath $installedDir)) {
        throw "vphone-windows install folder not found at $installedDir"
    }
    $destExe = Join-Path $installedDir 'vphone-windows.exe'
    Copy-Item -LiteralPath $Out -Destination $destExe -Force
    Write-Host "Installed: $destExe"

    $sh = New-Object -ComObject WScript.Shell
    $shortcuts = @(
        (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\vphone-windows\vphone-windows.lnk'),
        (Join-Path ([Environment]::GetFolderPath('Desktop')) 'vphone-windows.lnk')
    )
    foreach ($lnkPath in $shortcuts) {
        $parent = Split-Path -Parent $lnkPath
        if (Test-Path -LiteralPath $parent) {
            $lnk = $sh.CreateShortcut($lnkPath)
            $lnk.TargetPath = $destExe
            $lnk.Arguments = ''
            $lnk.WorkingDirectory = $installedDir
            if (Test-Path -LiteralPath (Join-Path $installedDir 'vphone.ico')) {
                $lnk.IconLocation = (Join-Path $installedDir 'vphone.ico') + ',0'
            }
            $lnk.Description = 'Launch iOS Emulator (vphone-windows)'
            $lnk.Save()
            Write-Host "Updated shortcut: $lnkPath"
        }
    }
}
