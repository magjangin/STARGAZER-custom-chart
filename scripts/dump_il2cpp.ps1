param(
    [string]$GameDir = $(if ($env:GAME_PATH) { $env:GAME_PATH } else { "H:\steam\steamapps\common\Sixtar Gate STARGAZER" }),
    [string]$OutputDir = "$PSScriptRoot\..\il2cpp_dump",
    [string]$DumperExe = $(if ($env:IL2CPP_DUMPER) { $env:IL2CPP_DUMPER } else { "H:\source\repos\rea tool mods\tools\il2cppdumper\Il2CppDumper.exe" })
)

$ErrorActionPreference = "Stop"
$Assembly = Join-Path $GameDir "GameAssembly.dll"
$Metadata = Join-Path $GameDir "Sixtar Gate STARGAZER_Data\il2cpp_data\Metadata\global-metadata.dat"
if (-not (Test-Path $Metadata)) {
    $detectedMeta = Get-ChildItem -Path $GameDir -Directory -Filter "*_Data" -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName "il2cpp_data\Metadata\global-metadata.dat" } |
        Where-Object { Test-Path $_ } |
        Select-Object -First 1
    if ($detectedMeta) { $Metadata = $detectedMeta }
}

if (-not (Test-Path $Assembly) -or -not (Test-Path $Metadata)) {
    throw "GameAssembly.dll 또는 global-metadata.dat을 찾을 수 없습니다: $GameDir"
}
if (-not (Test-Path $DumperExe)) {
    throw "Il2CppDumper.exe를 찾을 수 없습니다: $DumperExe (IL2CPP_DUMPER 환경 변수 또는 -DumperExe 지정)"
}

if (-not (Test-Path $OutputDir)) {
    New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
}

Write-Host "Running Il2CppDumper..." -ForegroundColor Cyan
$prevEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
try {
    "" | & $DumperExe $Assembly $Metadata $OutputDir
    if ($LASTEXITCODE -ne 0) {
        throw "Il2CppDumper 실행 실패 (exit $LASTEXITCODE)"
    }
} finally {
    $ErrorActionPreference = $prevEap
}
if ($LASTEXITCODE -ne 0) {
    throw "Il2CppDumper 실행 실패 (exit=$LASTEXITCODE)"
}
Write-Host "Dump completed: $OutputDir" -ForegroundColor Green
