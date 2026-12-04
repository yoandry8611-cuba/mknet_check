<#
.SYNOPSIS
  Compila MKnETchecK y genera el instalador MKnETchecK_Setup.exe (sin necesidad de Visual Studio).

.DESCRIPTION
  Requisitos en la máquina de compilación (Windows 10/11 x64):
    - .NET SDK 8        (https://dotnet.microsoft.com/download/dotnet/8.0)   -> winget install Microsoft.DotNet.SDK.8
    - Inno Setup 6      (https://jrsoftware.org/isdl.php)                    -> winget install JRSoftware.InnoSetup
  Si Inno Setup no está instalado, el script intenta instalarlo con winget o Chocolatey.
  El equipo donde se INSTALA el resultado no necesita .NET ni nada más (la aplicación incluye su propio runtime).

.EXAMPLE
  .\build.ps1                 # pruebas + publicar + instalador
  .\build.ps1 -SkipTests      # sin pruebas
  .\build.ps1 -Version 1.2.0  # fija la versión
#>
param(
    [string]$Version = "1.0.0",
    [switch]$SkipTests,
    [switch]$SkipInstaller,
    [switch]$StrictTests
)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$publish = Join-Path $PSScriptRoot "publish\win-x64"
$dist    = Join-Path $PSScriptRoot "dist"

function Step($t) { Write-Host "`n=== $t ===" -ForegroundColor Cyan }

Step "Comprobando .NET SDK"
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "No se encontró 'dotnet'. Instala el SDK de .NET 8: winget install Microsoft.DotNet.SDK.8" }
dotnet --version

if (-not $SkipTests) {
    Step "Pruebas de conectividad reales del motor (ICMP, TCP, UDP, HTTP, HTTPS)"
    dotnet run --project tests\MKnETchecK.SelfTest -c Release
    $e1 = $LASTEXITCODE
    Step "Pruebas de persistencia e historial (SQLite)"
    dotnet run --project tests\MKnETchecK.DataTest -c Release
    $e2 = $LASTEXITCODE
    if ($e1 -ne 0 -or $e2 -ne 0) {
        if ($StrictTests) { throw "Alguna prueba falló (motor=$e1, datos=$e2)." }
        Write-Warning "Alguna prueba falló (motor=$e1, datos=$e2). Revisa la salida de arriba. Continúo con la compilación."
    }
}

Step "Publicando la aplicación (win-x64, autocontenida)"
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish src\MKnETchecK.App\MKnETchecK.App.csproj -c Release -r win-x64 --self-contained true `
    -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false -p:Version=$Version -p:AssemblyVersion="$Version.0" -p:FileVersion="$Version.0" `
    -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish falló." }
if (-not (Test-Path (Join-Path $publish "MKnETchecK.exe"))) { throw "No se generó MKnETchecK.exe" }
New-Item -ItemType Directory -Force $dist | Out-Null

Step "Creando versión portable (zip)"
$zip = Join-Path $dist "MKnETchecK_portable_win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $publish "*") -DestinationPath $zip
Write-Host "  $zip"

if (-not $SkipInstaller) {
    Step "Creando el instalador (Inno Setup)"
    function Find-Iscc {
        $c = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe")
        foreach ($p in $c) { if (Test-Path $p) { return $p } }
        $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue; if ($cmd) { return $cmd.Source }
        return $null
    }
    $iscc = Find-Iscc
    if (-not $iscc) {
        Write-Host "Inno Setup no encontrado; intentando instalarlo..." -ForegroundColor Yellow
        if (Get-Command winget -ErrorAction SilentlyContinue) { winget install --id JRSoftware.InnoSetup -e --silent --accept-package-agreements --accept-source-agreements }
        elseif (Get-Command choco -ErrorAction SilentlyContinue) { choco install innosetup -y --no-progress }
        $iscc = Find-Iscc
    }
    if (-not $iscc) { throw "No se pudo localizar Inno Setup 6 (ISCC.exe). Instálalo desde https://jrsoftware.org/isdl.php y vuelve a ejecutar." }
    & $iscc "/DMyAppVersion=$Version" "/DSourceDir=$publish" "installer\MKnETchecK.iss"
    if ($LASTEXITCODE -ne 0) { throw "ISCC falló." }
}

Step "Resultado"
Get-ChildItem $dist | Select-Object Name, @{n="MB";e={[math]::Round($_.Length/1MB,1)}} | Format-Table -AutoSize
Write-Host "Ejecutable:  $publish\MKnETchecK.exe"
Write-Host "Instalador:  $dist\MKnETchecK_Setup.exe"
