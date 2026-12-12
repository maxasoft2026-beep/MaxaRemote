# Builds MaxaRemote on Windows into .\dist (window + service + screen helper) and the installer.
# Needs the .NET 10 SDK; the installer needs Inno Setup 6 or 7 (without it only the files are made).
# -Sign: signs MaxaRemote*.exe/.dll, the uninstaller and the installer with the Certum Open Source
#        certificate (tools\sign.ps1; SimplySign Desktop must be signed in). Only for this public, free program.
param([switch]$Sign)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist\MaxaRemote'
$signScript = Join-Path $root 'tools\sign.ps1'
if ($Sign -and -not (Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Where-Object { $_.Issuer -match 'Certum' -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) })) {
    throw 'No Certum certificate in CurrentUser\My - sign in to SimplySign Desktop, or build without -Sign.'
}
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }

dotnet test (Join-Path $root 'tests\MaxaRemote.Core.Tests') -c Release
if ($LASTEXITCODE -ne 0) { throw "Tests failed ($LASTEXITCODE)" }
foreach ($project in 'MaxaRemote.Service', 'MaxaRemote.App', 'MaxaRemote.Screen') {
    dotnet publish (Join-Path $root "src\$project") -c Release -r win-x64 --self-contained false -o $dist
    if ($LASTEXITCODE -ne 0) { throw "Publish of $project failed ($LASTEXITCODE)" }
}
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $dist 'LICENSE.txt')
Write-Host "Done: $dist"

$signArgs = @()
if ($Sign) {
    Write-Host 'Signing (Certum)...'
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $signScript (Get-ChildItem $dist -File | Where-Object { $_.Name -like 'MaxaRemote*' -and $_.Extension -in '.exe', '.dll' } | ForEach-Object FullName)
    if ($LASTEXITCODE -ne 0) { throw 'Signing failed' }
    # Inno Setup signs the installer and the uninstaller with the same script.
    $signArgs = @('/DSign', "/Smrsign=powershell.exe -NoProfile -ExecutionPolicy Bypass -File `$q$signScript`$q `$f")
}

# Installer: dist\MaxaRemote-Setup-<version>.exe
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version | Select-Object -First 1
$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe", "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($iscc) {
    & $iscc /Q "/DAppVersion=$version" "/DDistDir=$dist" "/O$(Join-Path $root 'dist')" @signArgs (Join-Path $root 'installer\MaxaRemote.iss')
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed ($LASTEXITCODE)" }
    $setup = Join-Path $root "dist\MaxaRemote-Setup-$version.exe"
    Write-Host "Installer: $setup"
    Write-Host ("SHA-256: " + (Get-FileHash $setup -Algorithm SHA256).Hash)
} else { Write-Warning 'Inno Setup not found - no installer made.' }
