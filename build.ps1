<#
    Compila o Arquipelago Perdido, instala no jogo e monta o zip de distribuicao.

        .\build.ps1              compila e instala (BepInEx + plugin + assets) na pasta do jogo
        .\build.ps1 -Package     idem e gera dist\ArquipelagoPerdido-<versao>.zip (extrair na pasta do jogo)
        .\build.ps1 -Package -NoInstall   so gera o zip, sem instalar (a pasta do jogo nao e tocada)
        .\build.ps1 -Models      regera os modelos 3D no Blender antes de compilar
        .\build.ps1 -Run         idem e abre o jogo pelo Steam
        .\build.ps1 -Uninstall   tira o BepInEx e o plugin da pasta do jogo

    Tudo fica no D: (D:\tools): .NET SDK, caches do NuGet, temporarios, Blender.
#>
[CmdletBinding()]
param(
    [string]$GameDir = "D:\SteamLibrary\steamapps\common\How to Fish\How to Fish",
    [switch]$Package,
    [switch]$Models,
    [switch]$Run,
    [switch]$NoInstall,
    [switch]$Uninstall,
    [string]$Configuration = "Release",
    [string]$Tools = "D:\tools"
)
$ErrorActionPreference = "Stop"
$Repo    = Split-Path -Parent $MyInvocation.MyCommand.Path
$Project = Join-Path $Repo "src\ArquipelagoPerdido\ArquipelagoPerdido.csproj"
$Pack    = Join-Path $Repo "vendor\BepInExPack"
$Assets  = Join-Path $Repo "assets"
$Exe     = Join-Path $GameDir "How to Fish.exe"
if (-not (Test-Path $Exe)) { throw "How to Fish.exe nao encontrado em $GameDir (use -GameDir)." }
$PluginDir = Join-Path $GameDir "BepInEx\plugins\ArquipelagoPerdido"

if ($Uninstall) {
    foreach ($p in "winhttp.dll", "doorstop_config.ini", ".doorstop_version", "changelog.txt") {
        $f = Join-Path $GameDir $p; if (Test-Path $f) { Remove-Item $f -Force; Write-Host "removido $f" }
    }
    if (Test-Path $PluginDir) { Remove-Item $PluginDir -Recurse -Force; Write-Host "removido $PluginDir" }
    Write-Host "Sem BepInEx: o jogo abre sem mods. A pasta BepInEx\ (configs e logs) foi mantida." -ForegroundColor Green
    return
}

# ---- ambiente no D: ----
foreach ($d in "dotnet-home", "nuget", "appdata", "localappdata", "tmp") { New-Item -ItemType Directory -Force (Join-Path $Tools $d) | Out-Null }
$env:DOTNET_ROOT     = Join-Path $Tools "dotnet"
$env:DOTNET_CLI_HOME = Join-Path $Tools "dotnet-home"
$env:NUGET_PACKAGES  = Join-Path $Tools "nuget"
$env:APPDATA         = Join-Path $Tools "appdata"
$env:LOCALAPPDATA    = Join-Path $Tools "localappdata"
$env:TEMP            = Join-Path $Tools "tmp"; $env:TMP = $env:TEMP
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"; $env:DOTNET_NOLOGO = "1"; $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
$Dotnet = Join-Path $Tools "dotnet\dotnet.exe"

# ---- modelos 3D (Blender) ----
if ($Models) {
    $Blender = Get-ChildItem (Join-Path $Tools "blender") -Recurse -Filter blender.exe | Select-Object -First 1
    if (-not $Blender) { throw "Blender nao encontrado em $Tools\blender." }
    & $Blender.FullName --background --factory-startup --python (Join-Path $Repo "blender\build_all.py") -- (Join-Path $Assets "models")
    if ($LASTEXITCODE -ne 0) { throw "Blender falhou." }
}

# ---- compila ----
& $Dotnet build $Project -c $Configuration -v q -nologo "-p:GameDir=$GameDir"
if ($LASTEXITCODE -ne 0) { throw "Compilacao falhou." }
$Dll = Join-Path $Repo "src\ArquipelagoPerdido\bin\$Configuration\ArquipelagoPerdido.dll"

# ---- monta a pasta do plugin ----
$Stage = Join-Path $Repo "build\stage"
if (Test-Path $Stage) { Remove-Item $Stage -Recurse -Force }
Copy-Item $Pack $Stage -Recurse
$StagePlugin = Join-Path $Stage "BepInEx\plugins\ArquipelagoPerdido"
New-Item -ItemType Directory -Force $StagePlugin | Out-Null
Copy-Item $Dll $StagePlugin
foreach ($sub in "models", "sounds", "anims", "art") {
    $src = Join-Path $Assets $sub
    if (Test-Path $src) { Copy-Item $src (Join-Path $StagePlugin $sub) -Recurse }
}
Copy-Item (Join-Path $Repo "README.md") (Join-Path $StagePlugin "LEIA-ME.md") -ErrorAction SilentlyContinue
# Radar Nautico (complemento separado, o DLL fica versionado em vendor\RadarNautico): vai em todo zip, senao a
# instalacao apaga a pasta do plugin e os amigos ficam com o radar antigo
$Radar = Join-Path $Repo "vendor\RadarNautico"
if (-not (Test-Path (Join-Path $Radar "RadarNautico.dll"))) { throw "vendor\RadarNautico\RadarNautico.dll nao encontrado." }
Copy-Item (Join-Path $Radar "RadarNautico.dll") $StagePlugin
Copy-Item (Join-Path $Radar "LEIA-ME-Radar.md") $StagePlugin
Copy-Item (Join-Path $Repo "docs\LEIA-ME-INSTALAR.txt") (Join-Path $Stage "LEIA-ME-INSTALAR.txt")

# ---- instala no jogo (o mesmo conteudo do zip); -NoInstall so monta o pacote, sem tocar na pasta do jogo ----
if (-not $NoInstall) {
    if (Get-Process "How to Fish" -ErrorAction SilentlyContinue) { throw "Feche o How to Fish antes de instalar." }
    if (Test-Path $PluginDir) { Remove-Item $PluginDir -Recurse -Force }
    Copy-Item (Join-Path $Stage "*") $GameDir -Recurse -Force
    Write-Host "==> instalado em $GameDir" -ForegroundColor Green
}

if ($Package) {
    $ver = (Select-String -Path (Join-Path $Repo "src\ArquipelagoPerdido\Plugin.cs") -Pattern 'Version = "([^"]+)"').Matches[0].Groups[1].Value
    $Dist = Join-Path $Repo "dist"; New-Item -ItemType Directory -Force $Dist | Out-Null
    $Zip = Join-Path $Dist "ArquipelagoPerdido-$ver.zip"
    if (Test-Path $Zip) { Remove-Item $Zip }
    Compress-Archive -Path (Join-Path $Stage "*") -DestinationPath $Zip
    Write-Host "==> pacote: $Zip" -ForegroundColor Green
}

if ($Run) { Start-Process "steam://rungameid/4001890" }
