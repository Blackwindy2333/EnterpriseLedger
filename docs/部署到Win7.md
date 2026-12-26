# 企业台账系统 · Windows 7 部署说明

本文档面向把系统部署到 **Windows 7 SP1（32 位 / 64 位系统均可，程序本身是 x86 进程）** 的实施人员。交付形态是**免安装绿色文件夹**：不装 Visual Studio、不装 NuGet、不联网，双击 `EnterpriseLedger.exe` 即可运行。

---

## 一、Win7 前置（首次部署，一次性；顺序不可颠倒）

| 顺序 | 项目 | 说明 |
|---|---|---|
| 1 | Windows 7 **SP1**（Build 7601） | 用 `winver` 确认显示 “Service Pack 1”。非 SP1 装不上 .NET 4.8 |
| 2 | **KB4490628**（服务堆栈更新 SSU） | **必须先装，装完重启** |
| 3 | **KB4474419**（SHA-2 代码签名支持） | **装完重启**。跳过 2、3 步直接装 .NET 4.8 会报 `0x800b0109`（证书链不受信任）或「时间戳签名无法验证」，安装静默失败 |
| 4 | **.NET Framework 4.8 运行时** | **是 4.8，不是 4.8.1**（Win7 装不了 4.8.1）。**装完重启**。核对注册表 `HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full` 的 `Release` ≥ 528040 |
| 5 | VC++ 运行库 x86（可选） | 仅在启动时报缺少 `msvcp140.dll` / `vcruntime140.dll` 时安装随附的 `redist\vcredist_x86.exe`（Microsoft Visual C++ 2015–2022 Redistributable (x86) 14.44.35211，已做签名校验） |
| 6 | 磁盘空间 | ≥ 200 MB（含后续数据与导出文件余量） |

**安装顺序：SP1 → KB4490628 → 重启 → KB4474419 → 重启 → .NET Framework 4.8 运行时 → 重启 →（可选）VC++ x86。**

> 关于 VC++：本交付的 `x86\SQLite.Interop.dll` 已扫描导入表，未发现对 `msvcp140.dll` / `vcruntime140.dll` / `msvcr120.dll` 的依赖，属于静态链接，正常无需额外安装。为兜底仍随包附带 `redist\vcredist_x86.exe`。

---

## 二、交付物清单

```
D:\WorkBuddyWorkspace\EnterpriseLedger\        ← 完整解决方案（含源码、测试、git 历史）
├── EnterpriseLedger.sln
├── README.md
├── docs\部署到Win7.md                          ← 本文件
├── scripts\verify-release.ps1                  ← 交付前自检脚本（开发机运行）
├── redist\vcredist_x86.exe                     ← VC++ 兜底运行库（可选安装）
├── src\EnterpriseLedger\
│   └── bin\x86\Release\                        ← ★ 整个文件夹就是交付给客户的绿色版
└── tests\EnterpriseLedger.Tests\
```

### `src\EnterpriseLedger\bin\x86\Release\` 必须包含的文件（缺一不可）

| 文件 | 作用 |
|---|---|
| `EnterpriseLedger.exe` | 主程序（x86，.NET Framework 4.8） |
| `EnterpriseLedger.exe.config` | 运行时配置：`supportedRuntime v4.0 / sku=".NETFramework,Version=v4.8"`，以及 `System.Buffers`、`System.Memory`、`System.Numerics.Vectors`、`System.Runtime.CompilerServices.Unsafe` 的 `bindingRedirect`。**必须与 exe 放在一起**，缺失会抛 `FileLoadException` / 提示缺少 System.Memory |
| `NLog.config` | 日志配置：`Logs\ledger-{日期}.log`。缺失则无日志 |
| `System.Data.SQLite.dll` | SQLite 托管驱动 |
| `x86\SQLite.Interop.dll` | **x86 进程实际加载的原生 SQLite**（不能删；x64 目录在 64 位系统上也不会被 32 位进程使用） |
| `x64\SQLite.Interop.dll` | 保留项（32 位进程不使用） |
| `ClosedXML.dll`、`ClosedXML.Parser.dll`、`DocumentFormat.OpenXml.dll`、`DocumentFormat.OpenXml.Framework.dll`、`System.IO.Packaging.dll`、`ExcelNumberFormat.dll`、`Microsoft.Bcl.HashCode.dll`、`RBush.Signed.dll`、`SixLabors.Fonts.dll`、`System.Buffers.dll`、`System.Memory.dll`、`System.Runtime.CompilerServices.Unsafe.dll` | Excel 导出（ClosedXML）所需的托管依赖，**一个都不能少** |
| `NLog.dll` | 日志库 |
| `redist\vcredist_x86.exe` | 可选兜底运行库（非必需文件） |
| `*.pdb`、`RBush.dll`、`System.Numerics.Vectors.dll` | 调试符号 / 同一程序集别名 / 传递依赖，随目录一起拷贝即可，不要单独删除 |

> 不要拷贝 `obj\`、`Data\`、`Backup\`、`Logs\`、`Export\` 到新机器；这些运行期目录由程序首次启动自动创建。升级时**只覆盖 exe 与 DLL、config**，**不要删除或覆盖**客户现场已有的 `Data\`、`Backup\`、`Logs\`、`Export\`。

---

## 三、部署步骤

1. 确认 Win7 前置条件（第一节）全部满足并已重启。
2. 把 `src\EnterpriseLedger\bin\x86\Release\` **整个文件夹**拷到 Win7 机器的任意可写位置，例如 `D:\企业台账\`。
   - **不要放 `C:\Program Files\`**：该目录需要管理员权限才能写，程序要在同目录下创建 `Data\`、`Backup\`、`Logs\`、`Export\` 并写入数据库。
   - 路径中避免只读介质（光盘、只读共享）。
3. 双击 `EnterpriseLedger.exe`。
4. 首次启动自动创建 `Data\`、`Backup\`、`Logs\`、`Export\` 四个目录并建库（`Data\ledger.db`，schema user_version = 1）。
   - 首次启动时库中还没有历史数据，因此不会生成自动备份文件（这是预期行为）；**从第二次启动起，每次启动都会自动备份**到 `Backup\auto_yyyyMMdd_HHmmss.db`。
5. 关闭程序，打开 `Logs\ledger-{今天日期}.log` 用记事本查看（UTF-8），按下一节核对。

---

## 四、首次启动自检清单（Win7 目标机）

打开 `Logs\ledger-{今天日期}.log`，确认**没有 ERROR / FATAL**，并看到与下面等价的关键行（时间、目录为实际值）：

```
... | INFO  | ... | Logger | 企业台账系统 程序启动  版本=1.0.0.0  TargetFramework=.NETFramework,Version=v4.8
... | INFO  | ... | Logger | OS = Microsoft Windows NT 6.1.7601 Service Pack 1
... | INFO  | ... | Logger | CLR = 4.0.30319.xxxxx  TargetFramework = .NETFramework,Version=v4.8
... | INFO  | ... | Logger | 64bit进程 = False
... | INFO  | ... | Logger | 程序目录 = D:\企业台账\
... | INFO  | ... | Logger | 数据库迁移完成：user_version=1
... | INFO  | ... | Logger | 数据库初始化完成：D:\企业台账\Data\ledger.db
```

再次启动后还应看到：

```
... | INFO  | ... | Logger | 启动自动备份完成：D:\企业台账\Backup\auto_20261226_151321.db（112.0 KB）
... | INFO  | ... | Logger | 自动备份完成：auto_20261226_151321.db
```

自检判定：

- [ ] `OS` 行显示 `Microsoft Windows NT 6.1.7601 Service Pack 1` —— 说明系统是 Win7 SP1。
- [ ] `64bit进程 = False` —— 说明运行的是 x86 进程（若为 True，说明拿错了构建产物或平台配置不对）。
- [ ] `TargetFramework=.NETFramework,Version=v4.8` —— 说明 .NET 4.8 环境正确。
- [ ] `Data\ledger.db` 已生成；`Data\`、`Backup\`、`Logs\`、`Export\` 四个目录存在。
- [ ] 主窗口标题为「企业台账管理系统」，可新增企业 / 合同 / 租金段 / 收款，无弹框报错。
- [ ] 第二次启动后 `Backup\` 出现 `auto_*.db`。
- [ ] 菜单导出 Excel 正常生成 `.xlsx`，四个 Sheet 打开无误。

也可在 Win7 上打开 PowerShell 2.0 手工核对文件是否齐全（用 `Test-Path`）：

```powershell
$out = "D:\企业台账"
@("EnterpriseLedger.exe","EnterpriseLedger.exe.config","NLog.config","System.Data.SQLite.dll",
  "x86\SQLite.Interop.dll","x64\SQLite.Interop.dll","ClosedXML.dll","ClosedXML.Parser.dll",
  "DocumentFormat.OpenXml.dll","DocumentFormat.OpenXml.Framework.dll","System.IO.Packaging.dll",
  "ExcelNumberFormat.dll","Microsoft.Bcl.HashCode.dll","RBush.Signed.dll","SixLabors.Fonts.dll",
  "System.Buffers.dll","System.Memory.dll","System.Runtime.CompilerServices.Unsafe.dll","NLog.dll") |
  ForEach-Object { if (-not (Test-Path (Join-Path $out $_))) { "缺失：$_" } }
```

（开发机上可直接运行 `scripts\verify-release.ps1`，它会额外校验 PE 头为 x86、目标框架标记、`bindingRedirect`、Win7 清单等。）

---

## 五、常见问题

| 现象 | 原因与处理 |
|---|---|
| 提示需要 .NET Framework 4.8 / 启动即退出 | 回到第一节按顺序装 .NET 4.8 运行时（不是 4.8.1）并重启；确认注册表 `Release` ≥ 528040 |
| 安装 .NET 4.8 报 `0x800b0109`、证书链不受信任、时间戳签名无法验证 | 没先装 KB4490628 / KB4474419，或装后未重启。按 SP1 → KB4490628 → 重启 → KB4474419 → 重启 → .NET 4.8 的顺序重做 |
| 报缺 `msvcp140.dll` / `vcruntime140.dll` | 运行随附的 `redist\vcredist_x86.exe`，安装后重启程序（正常情况不需要） |
| 报缺 `System.Memory`、`System.Buffers`、`System.Runtime.CompilerServices.Unsafe` 或 `FileLoadException` | 检查 `EnterpriseLedger.exe.config` 是否与 exe 同目录且包含对应 `bindingRedirect`；不要把 exe 单独拷出来运行 |
| 报 `SQLite.Interop.dll` 无法加载 / `Unable to load DLL 'SQLite.Interop.dll'` | 确认 `x86\SQLite.Interop.dll` 相对 exe 所在目录存在，且没有被杀毒软件隔离；不要重命名 `x86` 文件夹 |
| 报权限错误 / 无法创建 `Data\ledger.db` | 程序不能放在 `C:\Program Files\` 等只读目录；把整个文件夹移到 `D:\企业台账\` 这类可写位置 |
| 启动时弹「启动自动备份失败」 | `Backup\` 不可写或磁盘满；程序仍可使用。清理磁盘或换可写目录后重启 |
| 数据异常，需要回退 | 关闭程序，用资源管理器把 `Backup\` 中相应备份文件（`manual_*` / `auto_*` / `auto_beforeRestore_*`）复制到 `Data\ledger.db` 覆盖（先另存当前 `ledger.db`）。也可在程序内「备份管理 → 恢复」，恢复前程序会自动另存当前库，恢复后按提示重启 |
| 换了电脑 / 重装系统 | 拷贝整个绿色文件夹（至少 `Data\ledger.db`、`Backup\`）到新机器的可写目录即可，无需安装数据库 |
| 时间 / 逾期天数不对 | 台账按本机系统日期计算；请确认系统日期时间与时区正确 |
| 日志越来越多 | 默认日志总量上限 32 MB（范围 1 MB–1024 MB），启动时从最早的日志开始自动删除直到不超限（最新正在写的日志始终保留）；可在「系统设置」调整。归档保留的日志文件名带序号（如 `ledger-20261226.00001.log`）属正常滚动 |

数据位置一览：

```
D:\企业台账\
├── EnterpriseLedger.exe ...
├── Data\ledger.db                      当前数据库（请定期备份）
├── Backup\auto_*.db                    每次启动自动备份（按保留份数自动轮转）
├── Backup\manual_*.db                  手动备份（永不自动清理）
├── Backup\auto_beforeRestore_*.db      恢复前安全备份（不自动清理）
├── Logs\ledger-*.log                   运行日志（UTF-8）
└── Export\                             默认导出目录
```

---

## 六、升级与迁移

- **升级**：关闭程序 → 用新版本 `bin\x86\Release\` 覆盖旧目录中的 exe / dll / `.exe.config` / `NLog.config`（保留 `redist\`）→ 启动。程序启动时按 `user_version` 自动执行数据库迁移（当前版本 1，无升级脚本）。
- **迁移到新机器**：把整个程序目录（含 `Data\`、`Backup\`）拷到新机器的可写位置，直接双击 exe。
- **卸载**：删除整个程序文件夹即可（无注册表、无系统目录写入、无服务）。如不再需要数据请先自行备份。

---

## 七、开发者：构建与打包自检

在源码仓库根目录**双击 `build.cmd`** 会先显示构建菜单，可选择：完整构建 x86（默认，推荐）、完整构建 x64、完整构建 x86 + x64、仅还原 NuGet 依赖、仅编译 x86 / x64 / 两者（跳过还原）、仅运行交付自检。完成后窗口停留显示结果。命令行可用 `-NoPause` 并用 `-Restore`、`-BuildX86`、`-BuildX64`、`-VerifyX86`、`-VerifyX64` 自由组合任务，例如 `build.cmd -NoPause -Restore -BuildX64`（不带任务开关的 `build.cmd -NoPause` 仍等价于旧默认完整 x86）。等价的命令行步骤如下：

```powershell
$msb = "D:\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe"
& $msb "EnterpriseLedger.sln" /t:Restore /p:Configuration=Release /p:Platform=x86 `
     /p:RestoreSources="https://repo.huaweicloud.com/repository/nuget/v3/index.json"
& $msb "EnterpriseLedger.sln" /p:Configuration=Release /p:Platform=x86 /t:Rebuild /v:minimal /nologo

# 交付前自检（可在源码目录或交付目录执行）
powershell -ExecutionPolicy Bypass -File scripts\verify-release.ps1
```

构建后目标 `VerifyWin7Compat` 已强制的校验项：`TargetFrameworkVersion == v4.8`、`PlatformTarget` 为 x86 或 x64 且与 `Platform` 一致、`$(Platform)\SQLite.Interop.dll`（x86 为 `x86\SQLite.Interop.dll`，x64 为 `x64\SQLite.Interop.dll`）存在、`NLog.config` 存在、全部运行时 DLL 已复制、`EnterpriseLedger.exe.config` 含 `bindingRedirect`、`app.manifest` 不含 `dpiAwareness`。任一失败构建直接失败。

`app.manifest` 明确了 Win7 `supportedOS` GUID `{35138b9a-5d96-4fbd-8e2d-a2440225f93a}`，不声明任何 DPI 节点。高 DPI 适配改由 `App.config` 的 `System.Windows.Forms.ApplicationConfigurationSection` → `DpiAwareness=PerMonitorV2` 在运行时设置：Win10 1703+ 使用 PerMonitorV2，Win8.1 使用 PerMonitor，Win7/8 由 WinForms 4.8 回落为系统级 DPI 感知（`SetProcessDPIAware`）。窗体仍为 `AutoScaleMode.Font`、微软雅黑 9pt、96 DPI 设计基准，首次显示前由 `Theme.ScaleFormForDpi` 按 `当前DPI / 96` 等比缩放整窗，随后 `Theme.ApplyDpiMetrics` 补齐 `SplitContainer` 分隔条/面板最小宽与 `DataGridView` 表头高/行高的相对缩放，并在运行期 `DpiChanged` 时按新旧 DPI 比例调整；Win7 在 100% 缩放下不做任何缩放，行为与旧版一致。**请勿给 `app.manifest` 添加 `dpiAware` 节点**：清单优先级高于 `App.config`，会覆盖运行时 DPI 配置并重新在 Win10 上造成位图拉伸模糊（构建的 `VerifyWin7Compat` 仍会拦截 `dpiAwareness`）。

> **可选 x64 构建**：x64 是附加选项，不属于 Win7 推荐交付。命令 `build.cmd -NoPause -Restore -BuildX64`，或 `& $msb "src\EnterpriseLedger\EnterpriseLedger.csproj" /p:Configuration=Release /p:Platform=x64 /t:Rebuild /v:minimal /nologo`，产物在 `src\EnterpriseLedger\bin\x64\Release\`；自检用 `powershell -ExecutionPolicy Bypass -File scripts\verify-release.ps1 -Platform x64`（会校验 PE Machine = 0x8664，其余 30 项与 x86 相同）。交付给 Win7 仍请使用 `bin\x86\Release\` 并在目标机按第四节核对 `64bit进程 = False`。

---

## 八、本次交付的验证记录与未验证项

**已在开发机完成（Windows 11，进程为 32 位托管进程）：**

- Release | x86 构建成功，`VerifyWin7Compat` 通过；
- 自动化测试全部通过（46 个原有测试 + 9 个新增 `ReviewRegressionTests` 代码审查回归，共 55 个；含高 DPI 回归 `DpiScalingTests` 与 8 个界面冒烟测试）；
- 高 DPI 显示实测（开发机 200% / 192 DPI）：进程 DPI 感知为 PerMonitor，主窗体 2534×1529、提醒中心 2026×1311 物理像素，整窗等比放大、文字清晰、无裁剪；96 DPI 下不做缩放；
- 将 `bin\x86\Release\` 整目录复制到干净临时目录（无源码、无 NuGet 的独立文件夹）启动：主窗口正常显示、四个运行目录与 `Data\ledger.db` 自动创建、日志含 `64bit进程 = False` 与 `TargetFramework=.NETFramework,Version=v4.8`、无 ERROR；第二次启动生成 `Backup\auto_*.db`；
- `EnterpriseLedger.exe.config` 含 `System.Memory`、`System.Buffers`、`System.Numerics.Vectors`、`System.Runtime.CompilerServices.Unsafe` 的 `bindingRedirect`；
- `app.manifest` 含 Win7 GUID 且不含任何 DPI 节点（`dpiAware` / `dpiAwareness` 均无）；`EnterpriseLedger.exe.config` 含 `System.Windows.Forms.ApplicationConfigurationSection` 的 `DpiAwareness=PerMonitorV2`；PE 头为 x86（0x014C）；
- `x86\SQLite.Interop.dll` 未发现对 VC++ 运行库 DLL 的导入依赖。
- （可选）Release | x64 构建成功，`VerifyWin7Compat` 通过，`verify-release.ps1 -Platform x64` 30 项自检通过（PE Machine = 0x8664，x86/x64 两个 `SQLite.Interop.dll` 均就位）；x64 产物复制到干净临时目录启动验证：进程存活、`Data\ledger.db` 自动创建、日志初始化完成、无 ERROR；

**尚未能在本环境验证：**

- **Windows 7 SP1 实机启动**：本机没有 Win7 环境（也没有 32 位 Win7 虚拟机），因此 `OS = Microsoft Windows NT 6.1.7601 Service Pack 1` 这一行需在目标机按第四节核对。
- Win7 安装 .NET 4.8 补丁顺序的实际效果（KB4490628 / KB4474419）需在目标机确认。
- 「没有装 VS / NuGet 的干净机器」已用独立目录模拟验证（程序不依赖开发环境的 PATH、注册表或 NuGet 缓存），但完全独立的物理机首次启动仍建议按第四节走一遍清单。
- 可选 x64 产物未在 Win7 x64 实机启动验证；Win7 交付建议使用 x86 产物。
