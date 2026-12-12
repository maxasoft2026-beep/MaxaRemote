# Builds MaxaRemote on Windows into .\dist (window + service + screen helper) and the installer.
# Needs the .NET 10 SDK; the installer needs Inno Setup 6 or 7 (without it only the files are made).
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist\MaxaRemote'
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }

dotnet test (Join-Path $root 'tests\MaxaRemote.Core.Tests') -c Release
if ($LASTEXITCODE -ne 0) { throw "Tests failed ($LASTEXITCODE)" }
foreach ($project in 'MaxaRemote.Service', 'MaxaRemote.App', 'MaxaRemote.Screen') {
    dotnet publish (Join-Path $root "src\$project") -c Release -r win-x64 --self-contained false -o $dist
    if ($LASTEXITCODE -ne 0) { throw "Publish of $project failed ($LASTEXITCODE)" }
}
Write-Host "Done: $dist"

# Installer: dist\MaxaRemote-Setup-<version>.exe
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version | Select-Object -First 1
$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe", "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($iscc) {
    & $iscc /Q "/DAppVersion=$version" "/DDistDir=$dist" "/O$(Join-Path $root 'dist')" (Join-Path $root 'installer\MaxaRemote.iss')
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed ($LASTEXITCODE)" }
    Write-Host "Installer: $(Join-Path $root "dist\MaxaRemote-Setup-$version.exe")"
} else { Write-Warning 'Inno Setup not found - no installer made.' }
# Not signed: Certum Open Source is only for programs with public code, and MaxaRemote is private for now.
