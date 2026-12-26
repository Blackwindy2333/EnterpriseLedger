<#
.SYNOPSIS
    企业台账系统 —— 交付前打包自检脚本（在开发机或交付目录上运行）。

.DESCRIPTION
    核对「双击 exe 即可运行」所需的全部文件、平台（x86 或 x64）、.NET 4.8 目标框架、
    exe.config 的 bindingRedirect（System.Memory / System.Buffers 等）、
    Win7 清单（supportedOS GUID、无 dpiAwareness）。任何一项失败脚本以退出码 1 结束。

.PARAMETER OutDir
    要检查的 Release 输出目录。默认是 x86 的 src\EnterpriseLedger\bin\x86\Release。

.PARAMETER Platform
    期望的进程位数：x86（默认，PE Machine 0x014C）或 x64（PE Machine 0x8664）。
    检查 x64 产物时请同时传 -Platform x64（build-release.ps1 会自动传入）。

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\verify-release.ps1
    powershell -ExecutionPolicy Bypass -File scripts\verify-release.ps1 -OutDir "D:\WorkBuddyWorkspace\EnterpriseLedger\src\EnterpriseLedger\bin\x86\Release"
    powershell -ExecutionPolicy Bypass -File scripts\verify-release.ps1 -OutDir "src\EnterpriseLedger\bin\x64\Release" -Platform x64
#>
param(
    [string]$OutDir = (Join-Path $PSScriptRoot "..\src\EnterpriseLedger\bin\x86\Release"),
    [ValidateSet("x86", "x64")]
    [string]$Platform = "x86"
)

$ErrorActionPreference = "Stop"

# 输出统一为 UTF-8：被 build-release.ps1 以管道调用（或单独重定向输出）时中文不乱码
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false) } catch { }

$out = [System.IO.Path]::GetFullPath($OutDir)
$script:fails = New-Object System.Collections.Generic.List[string]
$script:passes = New-Object System.Collections.Generic.List[string]

function Check-True([string]$name, [bool]$condition, [string]$detail) {
    if ($condition) {
        $script:passes.Add($name)
        Write-Host ("  [OK]   {0}" -f $name) -ForegroundColor Green
    } else {
        $script:fails.Add($name + "：" + $detail)
        Write-Host ("  [FAIL] {0} —— {1}" -f $name, $detail) -ForegroundColor Red
    }
}

Write-Host ("交付自检目录：{0}（平台：{1}）" -f $out, $Platform)
if (-not (Test-Path -LiteralPath $out)) {
    Write-Host ("✗ 输出目录不存在：{0}" -f $out) -ForegroundColor Red
    exit 1
}

# ---------------------------------------------------------------------------
# 1) 18 个必需文件（与实现 Prompt「打包要求」一致）
# ---------------------------------------------------------------------------
$must = @(
    "EnterpriseLedger.exe", "EnterpriseLedger.exe.config", "NLog.config",
    "System.Data.SQLite.dll", "x86\SQLite.Interop.dll", "x64\SQLite.Interop.dll",
    "ClosedXML.dll", "ClosedXML.Parser.dll", "DocumentFormat.OpenXml.dll",
    "DocumentFormat.OpenXml.Framework.dll", "System.IO.Packaging.dll",
    "ExcelNumberFormat.dll", "Microsoft.Bcl.HashCode.dll", "RBush.Signed.dll",
    "SixLabors.Fonts.dll", "System.Buffers.dll", "System.Memory.dll",
    "System.Runtime.CompilerServices.Unsafe.dll", "NLog.dll"
)
Write-Host "`n[1] 必需文件清单（19 项，含 18 项核心清单 + x64 保留）"
foreach ($rel in $must) {
    $full = Join-Path $out $rel
    $exists = Test-Path -LiteralPath $full
    $len = if ($exists) { (Get-Item -LiteralPath $full).Length } else { 0 }
    Check-True ("文件 " + $rel) ($exists -and $len -gt 0) "缺失或为空"
}

# 兜底运行库（非必需，但随交付物附带）
$redist = Join-Path $out "redist\vcredist_x86.exe"
if (Test-Path -LiteralPath $redist) {
    $rlen = (Get-Item -LiteralPath $redist).Length
    Write-Host ("  [INFO] 已附带兜底运行库 redist\vcredist_x86.exe（{0:N0} 字节）" -f $rlen)
} else {
    Write-Host "  [INFO] 未附带 redist\vcredist_x86.exe（正常运行时无需；仅在目标机报缺 VC 运行库时需要）"
}

# ---------------------------------------------------------------------------
# 2) exe.config：supportedRuntime + bindingRedirect
# ---------------------------------------------------------------------------
Write-Host "`n[2] EnterpriseLedger.exe.config"
$cfgPath = Join-Path $out "EnterpriseLedger.exe.config"
[xml]$cfg = Get-Content -LiteralPath $cfgPath -Raw -Encoding UTF8
$startup = $cfg.configuration.startup.supportedRuntime
Check-True "supportedRuntime version=v4.0" ($startup.version -eq "v4.0") ("实际：" + $startup.version)
Check-True "supportedRuntime sku=.NETFramework,Version=v4.8" ($startup.sku -eq ".NETFramework,Version=v4.8") ("实际：" + $startup.sku)
$cfgText = Get-Content -LiteralPath $cfgPath -Raw -Encoding UTF8
Check-True "含 bindingRedirect" ($cfgText -match "bindingRedirect") "exe.config 中没有 bindingRedirect"
foreach ($asm in @("System.Memory", "System.Buffers", "System.Runtime.CompilerServices.Unsafe", "System.Numerics.Vectors")) {
    Check-True ("bindingRedirect 覆盖 " + $asm) ($cfgText -match ('name="' + [regex]::Escape($asm) + '"')) "缺少该程序集的重定向"
}

# ---------------------------------------------------------------------------
# 3) 可执行文件：PE 机器码（x86 / x64）+ 目标框架标记
# ---------------------------------------------------------------------------
Write-Host "`n[3] EnterpriseLedger.exe（PE 头 / 目标框架）"
$exePath = Join-Path $out "EnterpriseLedger.exe"
$bytes = [System.IO.File]::ReadAllBytes($exePath)
$peOffset = [BitConverter]::ToInt32($bytes, 0x3C)
$machine = [BitConverter]::ToUInt16($bytes, $peOffset + 4)
if ($Platform -eq "x64") {
    $expectedMachine = 0x8664
    $machineLabel = "PE Machine = 0x8664（x64 / 64 位进程）"
} else {
    $expectedMachine = 0x014C
    $machineLabel = "PE Machine = 0x014C（x86 / 32 位进程）"
}
Check-True $machineLabel ($machine -eq $expectedMachine) ("实际：0x{0:X4}" -f $machine)
$ascii = [System.Text.Encoding]::ASCII.GetString($bytes)
Check-True "程序集标记含 .NETFramework,Version=v4.8" ($ascii.Contains(".NETFramework,Version=v4.8")) "未找到目标框架标记"

# ---------------------------------------------------------------------------
# 4) Win7 清单（检查源文件 app.manifest 与输出内嵌清单）
# ---------------------------------------------------------------------------
Write-Host "`n[4] Win7 兼容清单"
$manifestCandidates = @(
    (Join-Path $PSScriptRoot "..\src\EnterpriseLedger\app.manifest"),
    (Join-Path $out "app.manifest")
)
$manifestFile = $manifestCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if ($manifestFile) {
    $mf = Get-Content -LiteralPath $manifestFile -Raw -Encoding UTF8
    Check-True "app.manifest 含 Win7 supportedOS GUID {35138b9a-5d96-4fbd-8e2d-a2440225f93a}" ($mf -match "35138b9a-5d96-4fbd-8e2d-a2440225f93a") "缺少 Win7 GUID"
    $badDpi = "dpi" + "Awareness"
    Check-True "app.manifest 不含 Win8.1+ 的 dpiAwareness 节点" (-not ($mf -match $badDpi)) "含有 Win7 不支持的 DPI 节点"
} else {
    Write-Host "  [INFO] 未找到 app.manifest 源文件（仅检查输出目录时可忽略，构建目标 VerifyWin7Compat 已强制校验）"
}

# ---------------------------------------------------------------------------
# 5) 可选：.pdb 等调试符号（不参与判定）
# ---------------------------------------------------------------------------
Write-Host "`n===== 自检结果 ====="
if ($script:fails.Count -eq 0) {
    Write-Host ("✓ 全部 {0} 项检查通过，{1} 个必需文件就位（{2}）" -f $script:passes.Count, $must.Count, $out) -ForegroundColor Green
    exit 0
} else {
    Write-Host ("✗ {0} 项检查失败：" -f $script:fails.Count) -ForegroundColor Red
    $script:fails | ForEach-Object { Write-Host ("   - " + $_) -ForegroundColor Red }
    exit 1
}
