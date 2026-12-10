# Release build: tests, self-contained publish, then the Inno Setup installer.
# Usage:  .\build.ps1            (publish + installer)
#         .\build.ps1 -NoInstaller
param([switch]$NoInstaller)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

[xml]$proj = Get-Content src\GameOverlay\GameOverlay.csproj
$version = $proj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1

dotnet test -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Unit tests failed' }

if (Test-Path publish) { Remove-Item publish -Recurse -Force }
dotnet publish src\GameOverlay\GameOverlay.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishReadyToRun=true -o publish --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }

if (-not $NoInstaller) {
    $iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw 'Inno Setup 6 not found (winget install JRSoftware.InnoSetup)' }
    & $iscc /Q "/DAppVersion=$version" installer\GameOverlay.iss
    if ($LASTEXITCODE -ne 0) { throw 'Installer build failed' }
    Get-Item "installer\Output\GameOverlay-Setup-$version.exe"
}
