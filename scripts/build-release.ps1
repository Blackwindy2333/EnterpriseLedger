<#
.SYNOPSIS
    企业台账系统 —— 一键编译 Release x86 绿色版（双击仓库根目录的 build.cmd 调用本脚本）。

.DESCRIPTION
    自动完成以下步骤：
      1. 定位 Visual Studio 的 MSBuild（vswhere → 常见安装路径 → PATH → 环境变量 MSBUILD_EXE）；
      2. 还原 NuGet 依赖：优先华为云镜像，失败自动回退官方源（可用环境变量 NUGET_SOURCE 指定源）；
      3. 以 Release | x86 重新生成 src\EnterpriseLedger\EnterpriseLedger.csproj；
      4. 运行 scripts\verify-release.ps1 核对交付文件、bindingRedirect、x86 与 Win7 清单；
      5. 全过程写入仓库根目录的 build.log（已在 .gitignore 中忽略，不会提交到 git）。
    产物：src\EnterpriseLedger\bin\x86\Release\EnterpriseLedger.exe（整个 Release 目录可直接拷走运行）。

.PARAMETER NoPause
    编译结束后不等待回车（供命令行 / CI 调用）。双击运行时不要加此参数。

.PARAMETER NoMirror
    还原依赖时不使用华为云镜像，直接使用 NuGet 官方源。

.EXAMPLE
    build.cmd
    build.cmd -NoPause
    build.cmd -NoMirror -NoPause
#>
[CmdletBinding()]
param(
    [switch]$NoPause,
    [switch]$NoMirror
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
$outDir = Join-Path $projectDir "bin\x86\Release"
$exeFile = Join-Path $outDir "EnterpriseLedger.exe"
$verifyScript = Join-Path $scriptDir "verify-release.ps1"
$logFile = Join-Path $root "build.log"

$mirrorUrl = "https://repo.huaweicloud.com/repository/nuget/v3/index.json"
$officialUrl = "https://api.nuget.org/v3/index.json"

$script:exitCode = 0
$script:transcriptStarted = $false

function Write-Section([string]$title) {
    Write-Host ""
    Write-Host ("==== " + $title + " ====") -ForegroundColor Cyan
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

try {
    Push-Location -LiteralPath $root

    try {
        Start-Transcript -Path $logFile -Append | Out-Null
        $script:transcriptStarted = $true
    } catch { }

    Write-Host "==================================================" -ForegroundColor Cyan
    Write-Host "  企业台账系统 · 一键编译（Release | x86）" -ForegroundColor Cyan
    Write-Host "==================================================" -ForegroundColor Cyan
    Write-Host ("  仓库目录：{0}" -f $root)
    Write-Host ("  开始时间：{0:yyyy-MM-dd HH:mm:ss}" -f (Get-Date))

    # 0) 前置检查
    if (-not (Test-Path -LiteralPath $projectFile)) {
        throw ("找不到工程文件：" + $projectFile + "。请确认 build.cmd 位于仓库根目录，且 scripts\build-release.ps1 完整。")
    }
    if (-not (Test-Path -LiteralPath $verifyScript)) {
        throw ("找不到自检脚本：" + $verifyScript)
    }

    # 1) 定位 MSBuild
    Write-Section "1/4 定位 MSBuild"
    $msbuildPath = Find-MsBuild
    if (-not $msbuildPath) {
        throw "未找到 MSBuild.exe。请安装 Visual Studio（勾选「.NET 桌面开发」或 MSBuild 组件），或把环境变量 MSBUILD_EXE 设为 MSBuild.exe 的完整路径后重试。"
    }
    Write-Host ("  MSBuild：{0}" -f $msbuildPath)

    # 2) 还原 NuGet 依赖（镜像优先，失败回退官方源）
    Write-Section "2/4 还原 NuGet 依赖"
    $primaryUrl = $mirrorUrl
    if ($NoMirror) { $primaryUrl = $officialUrl }
    if ($env:NUGET_SOURCE) { $primaryUrl = $env:NUGET_SOURCE }

    $sources = New-Object System.Collections.Generic.List[string]
    $sources.Add($primaryUrl)
    if (-not $NoMirror -and $primaryUrl -ne $officialUrl) { $sources.Add($officialUrl) }

    $restored = $false
    foreach ($src in $sources) {
        if (-not $src) { continue }
        Write-Host ("  NuGet 源：{0}" -f $src)
        $code = Invoke-MSBuildStep @($projectFile, "/t:Restore", "/p:Configuration=Release", "/p:Platform=x86", ("/p:RestoreSources=" + $src), "/v:minimal", "/nologo")
        if ($code -eq 0) { $restored = $true; break }
        Write-Host ("  [!] 从该源还原失败（退出码 {0}），尝试下一个源……" -f $code) -ForegroundColor Yellow
    }
    if (-not $restored) {
        throw "NuGet 依赖还原失败。请检查网络或代理后重试；也可把环境变量 NUGET_SOURCE 设为可用的 NuGet v3 源。"
    }
    Write-Host "  依赖还原完成。" -ForegroundColor Green

    # 3) 编译 Release | x86
    Write-Section "3/4 生成 Release x86"
    $code = Invoke-MSBuildStep @($projectFile, "/t:Rebuild", "/p:Configuration=Release", "/p:Platform=x86", "/v:minimal", "/nologo")
    if ($code -ne 0) {
        throw ("MSBuild 编译失败（退出码 {0}）。常见原因：依赖未还原（检查网络）、文件被占用、构建后 Win7 兼容性校验未通过；请查看上方输出与 build.log。" -f $code)
    }
    if (-not (Test-Path -LiteralPath $exeFile)) {
        throw ("构建命令返回成功，但没有找到输出文件：" + $exeFile)
    }

    # 4) 交付自检
    Write-Section "4/4 交付自检（scripts\verify-release.ps1）"
    $psHostExe = Join-Path $env:WINDIR "System32\WindowsPowerShell\v1.0\powershell.exe"
    if (-not (Test-Path -LiteralPath $psHostExe)) { $psHostExe = "powershell.exe" }
    & $psHostExe -NoLogo -NoProfile -ExecutionPolicy Bypass -File $verifyScript -OutDir $outDir | ForEach-Object { Write-Host $_ }
    $verifyCode = $LASTEXITCODE
    if ($verifyCode -ne 0) {
        throw ("交付自检未通过（退出码 {0}），请查看上方的 [FAIL] 项。" -f $verifyCode)
    }

    $exeInfo = Get-Item -LiteralPath $exeFile
    Write-Host ""
    Write-Host "==================================================" -ForegroundColor Green
    Write-Host "  编译成功！" -ForegroundColor Green
    Write-Host "==================================================" -ForegroundColor Green
    Write-Host ("  可执行文件：{0}" -f $exeFile)
    Write-Host ("  文件大小  ：{0:N0} 字节" -f $exeInfo.Length)
    Write-Host ("  生成时间  ：{0:yyyy-MM-dd HH:mm:ss}" -f $exeInfo.LastWriteTime)
    Write-Host ("  绿色版目录：{0}" -f $outDir)
    Write-Host "  把上面的整个目录拷到任意可写位置，双击 EnterpriseLedger.exe 即可运行。"
    Write-Host ("  编译日志  ：{0}" -f $logFile)
} catch {
    $script:exitCode = 1
    Write-Host ""
    Write-Host "==================================================" -ForegroundColor Red
    Write-Host "  编译失败" -ForegroundColor Red
    Write-Host "==================================================" -ForegroundColor Red
    Write-Host ("  原因：{0}" -f $_.Exception.Message) -ForegroundColor Red
    Write-Host ("  编译日志：{0}" -f $logFile) -ForegroundColor Yellow
} finally {
    if ($script:transcriptStarted) {
        try { Stop-Transcript | Out-Null } catch { }
    }
    try { Pop-Location } catch { }
}

if (-not $NoPause) {
    Write-Host ""
    Write-Host "按回车键关闭此窗口..." -ForegroundColor DarkGray
    [void][Console]::ReadLine()
}
exit $script:exitCode
