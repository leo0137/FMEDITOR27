# FMEDITOR27 – Build-Skript für Windows (PowerShell 7+ oder Windows PowerShell 5.1)
#   .\build.ps1              # Restore, Build, Tests
#   .\build.ps1 -Publish     # zusätzlich self-contained Windows-Build nach .\artifacts\win-x64
#   .\build.ps1 -Run         # App starten
param(
    [ValidateSet('Debug', 'Release')] [string] $Configuration = 'Release',
    [switch] $Publish,
    [switch] $Run
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

dotnet --version | Out-Null
if ($LASTEXITCODE -ne 0) { throw '.NET SDK nicht gefunden. Bitte .NET 10 SDK installieren: https://dotnet.microsoft.com/download' }

dotnet restore FmEditor.slnx
dotnet build FmEditor.slnx -c $Configuration --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Build fehlgeschlagen.' }

dotnet test --solution FmEditor.slnx -c $Configuration --no-build
if ($LASTEXITCODE -ne 0) { throw 'Tests fehlgeschlagen.' }

if ($Publish) {
    dotnet publish src/FmEditor.App/FmEditor.App.csproj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/win-x64
    if ($LASTEXITCODE -ne 0) { throw 'Publish fehlgeschlagen.' }
    dotnet publish src/FmEditor.Probe/FmEditor.Probe.csproj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -o artifacts/win-x64
    if ($LASTEXITCODE -ne 0) { throw 'Publish (fmprobe) fehlgeschlagen.' }
    Write-Host "Fertig: artifacts\win-x64\FMEDITOR27.exe und artifacts\win-x64\fmprobe.exe"
}

if ($Run) {
    dotnet run --project src/FmEditor.App/FmEditor.App.csproj -c $Configuration --no-build
}
