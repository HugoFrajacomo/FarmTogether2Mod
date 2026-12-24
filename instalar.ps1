$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "  Farm Together 2 - Unlock Helper & Area Copy-Paste Mod" -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host ""

# 1. Verifica se o jogo está aberto
if (Get-Process -Name "FarmTogether2" -ErrorAction SilentlyContinue) {
    Write-Host "[AVISO] O Farm Together 2 está aberto! Feche o jogo antes de continuar." -ForegroundColor Yellow
    Read-Host "Feche o jogo e pressione ENTER para continuar"
}

# 2. Tenta detectar a pasta do Farm Together 2 automaticamente pela Steam
function Find-GameDir {
    $candidates = New-Object System.Collections.Generic.List[string]
    $candidates.Add("C:\Program Files (x86)\Steam\steamapps\common\Farm Together 2")
    $candidates.Add("C:\Program Files\Steam\steamapps\common\Farm Together 2")

    $steamPaths = @(
        "C:\Program Files (x86)\Steam\steamapps\libraryfolders.vdf",
        "C:\Program Files\Steam\steamapps\libraryfolders.vdf"
    )
    try {
        $regSteam = (Get-ItemProperty -Path "HKCU:\Software\Valve\Steam" -Name "SteamPath" -ErrorAction SilentlyContinue).SteamPath
        if ($regSteam) {
            $regSteamWin = $regSteam -replace "/", "\"
            $candidates.Add((Join-Path $regSteamWin "steamapps\common\Farm Together 2"))
            $steamPaths += (Join-Path $regSteamWin "steamapps\libraryfolders.vdf")
        }
    } catch {}

    foreach ($vdf in ($steamPaths | Select-Object -Unique)) {
        if (Test-Path $vdf) {
            $content = Get-Content $vdf -Raw
            $matches = [regex]::Matches($content, '"path"\s+"([^"]+)"')
            foreach ($m in $matches) {
                $libPath = $m.Groups[1].Value -replace "\\\\", "\"
                $candidates.Add((Join-Path $libPath "steamapps\common\Farm Together 2"))
            }
        }
    }

    foreach ($c in ($candidates | Select-Object -Unique)) {
        if (Test-Path (Join-Path $c "FarmTogether2.exe")) {
            return $c
        }
    }
    return $null
}

$gameDir = Find-GameDir
if ($gameDir) {
    Write-Host "Pasta do jogo encontrada: $gameDir" -ForegroundColor Green
    $confirm = Read-Host "Pressione ENTER para usar esta pasta ou digite outro caminho"
    if (-not [string]::IsNullOrWhiteSpace($confirm)) {
        $gameDir = $confirm.Trim('"')
    }
} else {
    Write-Host "Não foi possível localizar o Farm Together 2 automaticamente." -ForegroundColor Yellow
    $gameDir = (Read-Host "Cole o caminho da pasta onde está o FarmTogether2.exe").Trim('"')
}

if (-not (Test-Path (Join-Path $gameDir "FarmTogether2.exe"))) {
    Write-Host "[ERRO] FarmTogether2.exe não encontrado em: $gameDir" -ForegroundColor Red
    exit 1
}

# 3. Instala BepInEx 6 (IL2CPP win-x64) se ainda não estiver instalado
$bepCore = Join-Path $gameDir "BepInEx\core\BepInEx.Unity.IL2CPP.dll"
if (-not (Test-Path $bepCore)) {
    Write-Host ""
    Write-Host "BepInEx 6 (IL2CPP) não detectado. Baixando a versão oficial mais recente..." -ForegroundColor Cyan

    $html = Invoke-RestMethod -Uri "https://builds.bepinex.dev/projects/bepinex_be"
    $match = [regex]::Match($html, 'href="([^"]*BepInEx-Unity\.IL2CPP-win-x64[^"]*\.zip)"')
    if (-not $match.Success) {
        Write-Host "[ERRO] Não foi possível localizar o link de download do BepInEx 6 IL2CPP." -ForegroundColor Red
        Write-Host "Baixe manualmente em: https://builds.bepinex.dev/projects/bepinex_be" -ForegroundColor Yellow
        exit 1
    }

    $downloadUrl = "https://builds.bepinex.dev" + $match.Groups[1].Value
    $tempZip = Join-Path $env:TEMP "BepInEx6_IL2CPP_FT2.zip"

    Write-Host "Baixando: $downloadUrl"
    curl.exe -fSL -o $tempZip $downloadUrl
    if ($LASTEXITCODE -ne 0) {
        Write-Host "[ERRO] Falha ao baixar o BepInEx 6." -ForegroundColor Red
        exit 1
    }

    Write-Host "Extraindo BepInEx 6 na pasta do jogo..."
    tar.exe -xf $tempZip -C $gameDir
    Remove-Item $tempZip -Force -ErrorAction SilentlyContinue
    Write-Host "BepInEx 6 instalado com sucesso!" -ForegroundColor Green
} else {
    Write-Host "BepInEx 6 (IL2CPP) já está instalado." -ForegroundColor Green
}

# 4. Copia o plugin UnlockHelper.dll e a configuração padrão
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDll = Join-Path $scriptDir "dist\BepInEx\plugins\UnlockHelper\UnlockHelper.dll"
$srcCfg = Join-Path $scriptDir "dist\BepInEx\config\com.unlockhelper.ft2.cfg"

if (-not (Test-Path $srcDll)) {
    Write-Host "[ERRO] Arquivo do mod não encontrado: $srcDll" -ForegroundColor Red
    exit 1
}

$destPluginDir = Join-Path $gameDir "BepInEx\plugins\UnlockHelper"
$destConfigDir = Join-Path $gameDir "BepInEx\config"
New-Item -ItemType Directory -Force -Path $destPluginDir | Out-Null
New-Item -ItemType Directory -Force -Path $destConfigDir | Out-Null

Copy-Item $srcDll (Join-Path $destPluginDir "UnlockHelper.dll") -Force

$destCfg = Join-Path $destConfigDir "com.unlockhelper.ft2.cfg"
if ((Test-Path $srcCfg) -and (-not (Test-Path $destCfg))) {
    Copy-Item $srcCfg $destCfg -Force
}

Write-Host ""
Write-Host "==========================================================" -ForegroundColor Green
Write-Host "  Instalação concluída com sucesso!" -ForegroundColor Green
Write-Host "==========================================================" -ForegroundColor Green
Write-Host "Abra o Farm Together 2 pela Steam."
Write-Host "(Na primeira inicialização com BepInEx, pode demorar ~30s extras.)"
Write-Host ""
Write-Host "Atalhos principais:"
Write-Host "  ESC -> Mods    - Abrir Mod Menu nativo (ativar/desativar cada recurso)"
Write-Host "  F5 (na placa)  - Replicar configuracao para todas as placas identicas"
Write-Host "  F6             - Marcar 1o e 2o canto para copiar área"
Write-Host "  Clique Esq.    - Colar área no local do Preview 3D"
Write-Host "  R              - Girar área em 90 graus"
Write-Host "  F7 / ESC       - Reabrir preview / Cancelar"
Write-Host "  F8 / F9        - Mostrar/Ocultar / Minimizar overlay de desbloqueios"
Write-Host ""
