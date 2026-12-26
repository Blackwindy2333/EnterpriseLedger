<#
.SYNOPSIS
    企业台账系统 —— 构建脚本：可选「还原依赖 / 编译 Release x86 / 编译 Release x64 / 交付自检」。

.DESCRIPTION
    双击仓库根目录的 build.cmd（不带参数）会先显示交互菜单，可任选：
      完整构建 x86（推荐）、完整构建 x64、完整构建 x86 + x64、
      仅还原 NuGet 依赖、仅编译 x86 / x64 / 两者（跳过还原）、仅运行交付自检。

    命令行可用任务开关自由组合（此时不弹菜单）：
      -Restore      还原 NuGet 依赖（优先华为云镜像，失败自动回退官方源；NUGET_SOURCE 可覆盖）；
      -BuildX86     以 Release | x86 重新生成 src\EnterpriseLedger\EnterpriseLedger.csproj；
      -BuildX64     以 Release | x64 重新生成同一工程；
      -VerifyX86    仅对 x86 产物运行交付自检；
      -VerifyX64    仅对 x64 产物运行交付自检；
      -Menu         强制显示交互菜单（可配合 -NoPause 做脚本化测试）。
    只要显式指定了任意一个任务开关，就只执行指定的任务（不会默认还原依赖）；
    编译成功后会自动对刚编译的平台运行交付自检。
    一个任务开关都不带时：不带 -NoPause（双击）→ 交互菜单；带 -NoPause（CI / 旧脚本兼容）→ 默认完整 x86 流程。

.PARAMETER NoPause
    执行结束后不等待回车（供命令行 / CI 调用）。双击运行时不要加此参数。

.PARAMETER NoMirror
    还原依赖时不使用华为云镜像，直接使用 NuGet 官方源。

.PARAMETER Restore
    还原 NuGet 依赖（可与其他任务同时使用；单独使用时只还原、不编译）。

.PARAMETER BuildX86
    编译 Release x86，成功后自动运行 x86 交付自检。

.PARAMETER BuildX64
    编译 Release x64，成功后自动运行 x64 交付自检。

.PARAMETER VerifyX86
    仅运行 x86 交付自检（不编译、不还原）。

.PARAMETER VerifyX64
    仅运行 x64 交付自检（不编译、不还原）。

.PARAMETER Menu
    强制显示交互菜单（不能与任务开关同时使用）。

.EXAMPLE
    build.cmd                                         # 双击：交互菜单（直接回车 = 1 完整构建 x86）
    build.cmd -NoPause                                # 默认完整 x86：还原 + 编译 x86 + 自检
    build.cmd -NoPause -Restore                       # 仅还原 NuGet 依赖
    build.cmd -NoPause -BuildX86                      # 仅编译 x86（不还原）+ 自检
    build.cmd -NoPause -BuildX64                      # 仅编译 x64（不还原）+ 自检
    build.cmd -NoPause -Restore -BuildX64             # 还原 + 编译 x64 + 自检
    build.cmd -NoPause -Restore -BuildX86 -BuildX64   # 还原 + 同时编译两个平台 + 各自自检
    build.cmd -NoPause -VerifyX86                     # 仅运行 x86 交付自检
    build.cmd -NoMirror -NoPause                      # 默认完整 x86，还原直接走 nuget.org
#>
[CmdletBinding()]
param(
    [switch]$NoPause,
    [switch]$NoMirror,
    [switch]$Restore,
    [switch]$BuildX86,
    [switch]$BuildX64,
    [switch]$VerifyX86,
    [switch]$VerifyX64,
    [switch]$Menu
)

$ErrorActionPreference = "Stop"

# ---- 控制台编码统一为 UTF-8（解决中文 Windows 下 MSBuild 输出乱码）----
# MSBuild 以 UTF-8 输出，而中文 Windows 控制台默认是 GBK(936)。Windows PowerShell 5.1
# 通过管道读取原生命令输出时按 [Console]::OutputEncoding 解码，不改就会把中文读成乱码；
# 同时设置 $OutputEncoding，保证传给子进程（MSBuild、verify-release.ps1）的编码一致。
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
try {
    [Console]::OutputEncoding = $utf8NoBom
    $OutputEncoding = $utf8NoBom
} catch { }

$scriptDir = $PSScriptRoot
$root = [System.IO.Path]::GetFullPath((Join-Path $scriptDir ".."))
$projectDir = Join-Path $root "src\EnterpriseLedger"
$projectFile = Join-Path $projectDir "EnterpriseLedger.csproj"
$verifyScript = Join-Path $scriptDir "verify-release.ps1"
$logFile = Join-Path $root "build.log"

$mirrorUrl = "https://repo.huaweicloud.com/repository/nuget/v3/index.json"
$officialUrl = "https://api.nuget.org/v3/index.json"

$script:exitCode = 0
$script:transcriptStarted = $false
$script:stepNo = 0
$script:totalSteps = 0
$script:cancelled = $false

function Write-Section([string]$title) {
    Write-Host ""
    Write-Host ("==== " + $title + " ====") -ForegroundColor Cyan
}

function Start-Step([string]$title) {
    $script:stepNo++
    Write-Section ("{0}/{1} {2}" -f $script:stepNo, $script:totalSteps, $title)
}

function Find-MsBuild {
    # 1) 手动指定的环境变量
    if ($env:MSBUILD_EXE -and (Test-Path -LiteralPath $env:MSBUILD_EXE)) {
        return $env:MSBUILD_EXE
    }

    # 2) vswhere（Visual Studio 2017 及以后的安装器自带）
    $pf86 = ${env:ProgramFiles(x86)}
    if ($pf86) {
        $vswhere = Join-Path $pf86 "Microsoft Visual Studio\Installer\vswhere.exe"
        if (Test-Path -LiteralPath $vswhere) {
            try {
                $found = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
                if ($found -and (Test-Path -LiteralPath $found)) { return $found }
            } catch { }
        }
    }

    # 3) 常见安装路径（含本机已实测的 Visual Studio 18 Community）
    $candidates = New-Object System.Collections.Generic.List[string]
    $candidates.Add("D:\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe")
    foreach ($base in @($env:ProgramFiles, ${env:ProgramFiles(x86)})) {
        if (-not $base) { continue }
        foreach ($ver in @("18", "2022", "2019")) {
            foreach ($edition in @("Community", "Professional", "Enterprise", "BuildTools")) {
                $candidates.Add((Join-Path $base ("Microsoft Visual Studio\{0}\{1}\MSBuild\Current\Bin\MSBuild.exe" -f $ver, $edition)))
            }
        }
    }
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }

    # 4) PATH 中的 msbuild
    $cmd = Get-Command "msbuild.exe" -ErrorAction SilentlyContinue
    if ($cmd -and $cmd.Source) { return $cmd.Source }

    return $null
}

function Invoke-MSBuildStep([string[]]$arguments) {
    & $msbuildPath @arguments | ForEach-Object { Write-Host $_ }
    return $LASTEXITCODE
}

function Get-PlatformOutDir([string]$platform) {
    return (Join-Path $projectDir ("bin\{0}\Release" -f $platform))
}

function Invoke-BuildPlatform([string]$platform) {
    $code = Invoke-MSBuildStep @($projectFile, "/t:Rebuild", "/p:Configuration=Release", ("/p:Platform=" + $platform), "/v:minimal", "/nologo")
    if ($code -ne 0) {
        throw ("MSBuild 编译 Release {0} 失败（退出码 {1}）。常见原因：依赖未还原（检查网络，或先勾选「还原依赖」/ 加 -Restore）、文件被占用、构建后 Win7 兼容性校验未通过；请查看上方输出与 build.log。" -f $platform, $code)
    }
    $exe = Join-Path (Get-PlatformOutDir $platform) "EnterpriseLedger.exe"
    if (-not (Test-Path -LiteralPath $exe)) {
        throw ("构建命令返回成功，但没有找到输出文件：" + $exe)
    }
    Write-Host ("  ✓ Release {0} 编译完成。" -f $platform) -ForegroundColor Green
}

function Invoke-VerifyPlatform([string]$platform) {
    $platformOutDir = Get-PlatformOutDir $platform
    $psHostExe = Join-Path $env:WINDIR "System32\WindowsPowerShell\v1.0\powershell.exe"
    if (-not (Test-Path -LiteralPath $psHostExe)) { $psHostExe = "powershell.exe" }
    & $psHostExe -NoLogo -NoProfile -ExecutionPolicy Bypass -File $verifyScript -OutDir $platformOutDir -Platform $platform | ForEach-Object { Write-Host $_ }
    $verifyCode = $LASTEXITCODE
    if ($verifyCode -ne 0) {
        throw ("交付自检（{0}）未通过（退出码 {1}），请查看上方的 [FAIL] 项。" -f $platform, $verifyCode)
    }
    Write-Host ("  ✓ Release {0} 交付自检通过。" -f $platform) -ForegroundColor Green
}

try {
    Push-Location -LiteralPath $root

    try {
        Start-Transcript -Path $logFile -Append | Out-Null
        $script:transcriptStarted = $true
    } catch { }

    Write-Host "==================================================" -ForegroundColor Cyan
    Write-Host "  企业台账系统 · 构建脚本（还原依赖 / 编译 x86 / 编译 x64）" -ForegroundColor Cyan
    Write-Host "==================================================" -ForegroundColor Cyan
    Write-Host ("  仓库目录：{0}" -f $root)

    # ------------------------------------------------------------------
    # 决定本次要执行哪些任务
    # ------------------------------------------------------------------
    $hasExplicitTask = [bool]($Restore -or $BuildX86 -or $BuildX64 -or $VerifyX86 -or $VerifyX64)
    if ($Menu -and $hasExplicitTask) {
        throw "-Menu 不能与任务开关（-Restore / -BuildX86 / -BuildX64 / -VerifyX86 / -VerifyX64）同时使用。"
    }
    $showMenu = [bool]($Menu -or (-not $hasExplicitTask -and -not $NoPause))

    if ($showMenu) {
        Write-Host ""
        Write-Host "  请选择要执行的操作（输入序号后按回车）：" -ForegroundColor Cyan
        Write-Host "    [1] 完整构建 x86（推荐）：还原依赖 → 编译 Release x86 → 交付自检"
        Write-Host "    [2] 完整构建 x64：还原依赖 → 编译 Release x64 → 交付自检"
        Write-Host "    [3] 完整构建 x86 + x64：还原依赖 → 依次编译两个平台 → 各自交付自检"
        Write-Host "    [4] 仅还原 NuGet 依赖"
        Write-Host "    [5] 仅编译 Release x86（跳过还原，成功后自动自检）"
        Write-Host "    [6] 仅编译 Release x64（跳过还原，成功后自动自检）"
        Write-Host "    [7] 仅编译 Release x86 + x64（跳过还原，成功后自动自检）"
        Write-Host "    [8] 仅运行交付自检（不再编译）"
        Write-Host "    [0] 退出"
        $chosen = $null
        while (-not $chosen) {
            Write-Host "  请选择 [0-8]（直接回车 = 1）：" -NoNewline -ForegroundColor Yellow
            $line = [Console]::ReadLine()
            $isEof = ($null -eq $line)
            if ($isEof) { $line = "" }
            $choice = $line.Trim()
            if ($choice -eq "") { $choice = "1" }
            if ($choice -match '^[0-8]$') {
                $chosen = $choice
                break
            }
            Write-Host ("  输入无效：「{0}」，请输入 0-8 的数字。" -f $choice) -ForegroundColor Yellow
            if ($isEof) { $chosen = "0"; break }
        }

        if ($chosen -eq "0") {
            $script:cancelled = $true
        } elseif ($chosen -eq "1") {
            $Restore = $true; $BuildX86 = $true
        } elseif ($chosen -eq "2") {
            $Restore = $true; $BuildX64 = $true
        } elseif ($chosen -eq "3") {
            $Restore = $true; $BuildX86 = $true; $BuildX64 = $true
        } elseif ($chosen -eq "4") {
            $Restore = $true
        } elseif ($chosen -eq "5") {
            $BuildX86 = $true
        } elseif ($chosen -eq "6") {
            $BuildX64 = $true
        } elseif ($chosen -eq "7") {
            $BuildX86 = $true; $BuildX64 = $true
        } elseif ($chosen -eq "8") {
            Write-Host ""
            Write-Host "  请选择要自检的平台：" -ForegroundColor Cyan
            Write-Host "    [1] x86"
            Write-Host "    [2] x64"
            Write-Host "    [3] x86 + x64"
            $subChosen = $null
            while (-not $subChosen) {
                Write-Host "  请选择 [1-3]（直接回车 = 1）：" -NoNewline -ForegroundColor Yellow
                $line2 = [Console]::ReadLine()
                $isEof2 = ($null -eq $line2)
                if ($isEof2) { $line2 = "" }
                $c2 = $line2.Trim()
                if ($c2 -eq "") { $c2 = "1" }
                if ($c2 -eq "1") { $VerifyX86 = $true; $subChosen = "1" }
                elseif ($c2 -eq "2") { $VerifyX64 = $true; $subChosen = "2" }
                elseif ($c2 -eq "3") { $VerifyX86 = $true; $VerifyX64 = $true; $subChosen = "3" }
                else {
                    Write-Host ("  输入无效：「{0}」，请输入 1-3 的数字。" -f $c2) -ForegroundColor Yellow
                    if ($isEof2) { $script:cancelled = $true; break }
                }
            }
        }
    } elseif (-not $hasExplicitTask) {
        # 兼容旧用法：build.cmd -NoPause（未指定任何任务）→ 默认完整 x86 流程
        $Restore = $true
        $BuildX86 = $true
    }

    if ($script:cancelled) {
        Write-Host ""
        Write-Host "  已退出，未执行任何操作。" -ForegroundColor DarkGray
    } else {
        $verifyX86 = [bool]($BuildX86 -or $VerifyX86)
        $verifyX64 = [bool]($BuildX64 -or $VerifyX64)
        $needMsBuild = [bool]($Restore -or $BuildX86 -or $BuildX64)

        $plan = New-Object System.Collections.Generic.List[string]
        if ($Restore) { $plan.Add("还原依赖") }
        if ($BuildX86) { $plan.Add("编译 Release x86") }
        if ($BuildX64) { $plan.Add("编译 Release x64") }
        if ($verifyX86) { $plan.Add("交付自检 x86") }
        if ($verifyX64) { $plan.Add("交付自检 x64") }

        Write-Host ("  执行计划：{0}" -f ($plan -join " → "))
        Write-Host ("  开始时间：{0:yyyy-MM-dd HH:mm:ss}" -f (Get-Date))

        # 0) 前置检查
        if ($needMsBuild -and -not (Test-Path -LiteralPath $projectFile)) {
            throw ("找不到工程文件：" + $projectFile + "。请确认 build.cmd 位于仓库根目录，且 scripts\build-release.ps1 完整。")
        }
        if (($verifyX86 -or $verifyX64) -and -not (Test-Path -LiteralPath $verifyScript)) {
            throw ("找不到自检脚本：" + $verifyScript)
        }

        $script:stepNo = 0
        $script:totalSteps = 0
        if ($needMsBuild) { $script:totalSteps++ }
        if ($Restore) { $script:totalSteps++ }
        if ($BuildX86) { $script:totalSteps++ }
        if ($BuildX64) { $script:totalSteps++ }
        if ($verifyX86) { $script:totalSteps++ }
        if ($verifyX64) { $script:totalSteps++ }

        $msbuildPath = $null

        # 1) 定位 MSBuild（仅还原 / 编译需要）
        if ($needMsBuild) {
            Start-Step "定位 MSBuild"
            $msbuildPath = Find-MsBuild
            if (-not $msbuildPath) {
                throw "未找到 MSBuild.exe。请安装 Visual Studio（勾选「.NET 桌面开发」或 MSBuild 组件），或把环境变量 MSBUILD_EXE 设为 MSBuild.exe 的完整路径后重试。"
            }
            Write-Host ("  MSBuild：{0}" -f $msbuildPath)
        }

        # 2) 还原 NuGet 依赖（镜像优先，失败回退官方源）
        if ($Restore) {
            Start-Step "还原 NuGet 依赖"
            $primaryUrl = $mirrorUrl
            if ($NoMirror) { $primaryUrl = $officialUrl }
            if ($env:NUGET_SOURCE) { $primaryUrl = $env:NUGET_SOURCE }

            $sources = New-Object System.Collections.Generic.List[string]
            $sources.Add($primaryUrl)
            if (-not $NoMirror -and $primaryUrl -ne $officialUrl) { $sources.Add($officialUrl) }

            # 以第一个要编译的平台执行还原（两个平台共用同一份 packages 缓存；没有编译任务时用 x86）
            $restorePlatform = "x86"
            if (-not $BuildX86 -and $BuildX64) { $restorePlatform = "x64" }

            $restored = $false
            foreach ($src in $sources) {
                if (-not $src) { continue }
                Write-Host ("  NuGet 源：{0}" -f $src)
                $code = Invoke-MSBuildStep @($projectFile, "/t:Restore", "/p:Configuration=Release", ("/p:Platform=" + $restorePlatform), ("/p:RestoreSources=" + $src), "/v:minimal", "/nologo")
                if ($code -eq 0) { $restored = $true; break }
                Write-Host ("  [!] 从该源还原失败（退出码 {0}），尝试下一个源……" -f $code) -ForegroundColor Yellow
            }
            if (-not $restored) {
                throw "NuGet 依赖还原失败。请检查网络或代理后重试；也可把环境变量 NUGET_SOURCE 设为可用的 NuGet v3 源。"
            }
            Write-Host "  依赖还原完成。" -ForegroundColor Green
        }

        # 3) 编译（x86 和/或 x64）
        $builtPlatforms = New-Object System.Collections.Generic.List[string]
        if ($BuildX86) {
            Start-Step "生成 Release x86"
            Invoke-BuildPlatform "x86"
            $builtPlatforms.Add("x86")
        }
        if ($BuildX64) {
            Start-Step "生成 Release x64"
            Invoke-BuildPlatform "x64"
            $builtPlatforms.Add("x64")
        }

        # 4) 交付自检（编译成功的平台自动自检；也可用 -VerifyX86 / -VerifyX64 单独运行）
        if ($verifyX86) {
            Start-Step "交付自检 x86（scripts\verify-release.ps1）"
            Invoke-VerifyPlatform "x86"
        }
        if ($verifyX64) {
            Start-Step "交付自检 x64（scripts\verify-release.ps1）"
            Invoke-VerifyPlatform "x64"
        }

        # 5) 汇总
        $doneTitle = "交付自检通过！"
        if ($builtPlatforms.Count -gt 0) {
            $doneTitle = "编译成功！"
        } elseif ($Restore -and -not ($verifyX86 -or $verifyX64)) {
            $doneTitle = "依赖还原完成！"
        }
        Write-Host ""
        Write-Host "==================================================" -ForegroundColor Green
        Write-Host ("  " + $doneTitle) -ForegroundColor Green
        Write-Host "==================================================" -ForegroundColor Green
        Write-Host ("  已执行：{0}" -f ($plan -join " → "))
        foreach ($pf in $builtPlatforms) {
            $exeFile = Join-Path (Get-PlatformOutDir $pf) "EnterpriseLedger.exe"
            $exeInfo = Get-Item -LiteralPath $exeFile
            Write-Host ("  可执行文件（{0}）：{1}" -f $pf, $exeFile)
            Write-Host ("    文件大小 {0:N0} 字节，生成时间 {1:yyyy-MM-dd HH:mm:ss}" -f $exeInfo.Length, $exeInfo.LastWriteTime)
            Write-Host ("    绿色版目录：{0}" -f (Get-PlatformOutDir $pf))
        }
        if ($builtPlatforms.Count -gt 0) {
            Write-Host "  把上面的整个 Release 目录拷到任意可写位置，双击 EnterpriseLedger.exe 即可运行。"
        }
        Write-Host ("  编译日志：{0}" -f $logFile)
    }
} catch {
    $script:exitCode = 1
    Write-Host ""
    Write-Host "==================================================" -ForegroundColor Red
    Write-Host "  执行失败" -ForegroundColor Red
    Write-Host "==================================================" -ForegroundColor Red
    Write-Host ("  原因：{0}" -f $_.Exception.Message) -ForegroundColor Red
    Write-Host ("  编译日志：{0}" -f $logFile) -ForegroundColor Yellow
} finally {
    if ($script:transcriptStarted) {
        try { Stop-Transcript | Out-Null } catch { }
    }
    try { Pop-Location } catch { }
}

if (-not $NoPause -and -not $script:cancelled) {
    Write-Host ""
    Write-Host "按回车键关闭此窗口..." -ForegroundColor DarkGray
    [void][Console]::ReadLine()
}
exit $script:exitCode
