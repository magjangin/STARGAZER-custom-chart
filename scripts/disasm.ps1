param(
    [Parameter(Mandatory=$false)][string]$Class,
    [Parameter(Mandatory=$false)][string]$Method,
    [string]$OutFile,
    [string]$Binary = $(if ($env:GAME_PATH) { Join-Path $env:GAME_PATH "GameAssembly.dll" } else { "H:\steam\steamapps\common\Sixtar Gate STARGAZER\GameAssembly.dll" }),
    [string]$DumpCs = "$PSScriptRoot\..\il2cpp_dump\dump.cs",
    [string]$ScriptJson = "$PSScriptRoot\..\il2cpp_dump\script.json",
    [string]$ToolPy = $(if ($env:REA_TOOLS_DIR) { Join-Path $env:REA_TOOLS_DIR "il2cpp_asm.py" } else { "H:\source\repos\rea tool mods\tools\il2cpp_asm.py" })
)

$ErrorActionPreference = "Stop"
if (-not (Test-Path $ToolPy)) { throw "il2cpp_asm.py를 찾을 수 없습니다: $ToolPy (REA_TOOLS_DIR 또는 -ToolPy 지정)" }
if (-not (Test-Path $Binary)) { throw "GameAssembly.dll을 찾을 수 없습니다: $Binary" }
if (-not (Test-Path $DumpCs)) { throw "dump.cs를 찾을 수 없습니다: $DumpCs (scripts/dump_il2cpp.ps1 먼저 실행)" }
if (-not (Test-Path $ScriptJson)) { throw "script.json을 찾을 수 없습니다: $ScriptJson (scripts/dump_il2cpp.ps1 먼저 실행)" }
if (-not $Class -and -not $Method) { throw "-Class 또는 -Method 중 하나는 지정해야 합니다." }

$cmdArgs = @(
    $ToolPy,
    "--binary", $Binary,
    "--dump", $DumpCs,
    "--script-json", $ScriptJson
)

if ($Class) { $cmdArgs += @("--class", $Class) }
if ($Method) { $cmdArgs += @("--method", $Method) }
if ($OutFile) { $cmdArgs += @("--out", $OutFile) }

$pythonExe = @('python', 'python3', 'py') | Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1
if (-not $pythonExe) {
    throw "python(또는 python3/py) 명령을 찾을 수 없습니다. PATH에 Python을 추가하세요."
}

$prevEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
try {
    & $pythonExe $cmdArgs
    if ($LASTEXITCODE -ne 0) {
        throw "il2cpp_asm.py 실행 실패 (exit $LASTEXITCODE)"
    }
} finally {
    $ErrorActionPreference = $prevEap
}
