# 企业台账管理系统（EnterpriseLedger）

面向园区 / 楼宇出租管理的 Windows 桌面台账系统：企业档案、合同、租金段、收款流水、楼层房号、走访记录、提醒、汇总、Excel 导出、备份恢复、日志，一套装好即可使用。

- **交付形态**：免安装绿色文件夹，x86 编译产物，双击 `EnterpriseLedger.exe` 即可运行。
- **技术栈**：C# 7.3 / .NET Framework 4.8 / WinForms / System.Data.SQLite 1.0.119 / ClosedXML 0.105.1 / NLog 5.5.1。
- **运行目录**：程序同目录下的 `Data\`、`Backup\`、`Logs\`、`Export\`，首次启动自动创建，不需要管理员权限、不联网。
- **部署说明**：见 [docs/部署到Win7.md](docs/部署到Win7.md)；**关键实现决策**见 [docs/决策记录.md](docs/决策记录.md)。

---

## 1. 功能一览

| 模块 | 说明 |
|---|---|
| 企业档案 | 新增 / 编辑 / 删除 / 关键字搜索（企业名、联系人、房号等）/ 按状态筛选；右侧详情展示联系方式、法人、备注、特别需求（离开输入框自动保存） |
| 合同 | 一家企业可建多份合同，每份合同独立一行；合同可关联多个房号；同一房号同一时间只能被一份“现行”合同（未结束、占用中）关联，合同到期结束后自动解除占用（续租请调整到期日或房号）；支持合同期、押金、状态、备注；合同与房号关联在同一事务中保存，失败整体回滚 |
| 租金段 | 每份合同下可建多个租金段（期间、交租日、应收金额、备注），**没有实收字段**；应收金额必须 &gt; 0；银行转账等多笔收款全部来自「收款流水」 |
| 收款流水 | 对同一租金段可新增 / 编辑 / 删除多笔收款，金额必须 &gt; 0，收款日期必填；超过应收只弹确认不阻断，照实计入年度汇总、不倒扣；删除租金段会提示并级联删除其收款流水 |
| 租金属性 | 已收讫（累计实收 ≥ 应收，不提醒）、部分付款（含逾期显示）、逾期（显示逾期天数）、待交（距交租日 ≤ 提醒提前天数时显示剩余天数，默认 30 天）、未到期；每条租金段的累计实收始终从收款流水聚合 |
| 提醒中心 | 两类提醒独立计算：交租提醒（按租金段状态）与合同到期提醒（到期前“提醒提前天数”内提示「还有 N 天到期」，过期警示「已过期 N 天」；两类提醒共用同一个可配置天数，默认 30 天）；启动时弹出，主窗体状态栏与按钮角标同步显示；双击或“查看所选企业”按用户最近聚焦的提醒表选中行跳转对应企业 |
| 楼层 / 房号 | 楼层、房号自由增删改（自然排序）；楼层面积 = 已租面积 + 空置面积；有合同的房号不可删除 / 不可换楼层 |
| 走访记录 | 每家企业多条走访记录（日期 + 内容），可新增 / 编辑 / 删除 |
| 特别需求 | 每家企业一段特别需求文本，主界面右侧直接编辑，离开输入框或切换企业时自动保存 |
| 费用汇总 | 按楼层 / 全楼汇总面积（已租、空置、出租率）；年度收租总额按 **每笔收款的 PayDate 归年**（方案 B），C# `decimal` 累加，跨年分次付款精确分摊 |
| Excel 导出 | 4 个 Sheet：`明细`、`收款明细`、`汇总`、`走访记录`；表头蓝底白字、冻结首行，明细/收款明细/走访记录自动加筛选与边框；汇总表按楼层/全楼出面积与出租率、年度收租总额（按年合计行、数字格式、横向打印、表头行重复）；收款明细底部有年度合计行；走访记录内容自动换行；逾期行浅红底深红字、待交行浅黄底；列宽全部显式指定（不使用 `AdjustToContents()`）；导出后自检「收款明细按年合计 == 汇总年度收租总额」 |
| 备份管理 | 每次启动自动备份（首次启动尚无历史数据时跳过；若本次启动已因“迁移前备份”生成过自动备份，不重复生成）；数据库结构需要升级时先自动备份当前库，备份失败则中止升级；自动备份超过保留份数时只清理最旧的 `auto_` 文件，手动备份与恢复前备份永不清理；恢复前先自动备份当前库，恢复后提示重启；可手动备份 / 恢复 / 删除 |
| 系统设置 | 自动备份保留份数（默认 10，范围 1–999）、日志总量上限（默认 32 MB，范围 1 MB–1024 MB）、提醒提前天数（默认 30，范围 0–365）；三项先整体校验，再在同一事务写入（不会半更新） |
| 日志 | NLog 按天写入 `Logs\ledger-{日期}.log`（UTF-8），记录启动环境（OS / CLR / 64bit进程 / 目录 / 版本）、数据库迁移、备份、清理、提醒计算与异常；启动时日志总量超过阈值会从最旧的日志开始尝试删除直到不超限，某个旧文件删不掉会跳过并继续尝试下一个，**任何情况下都不删最新（可能正在写入）的日志** |
| 健壮性 | 全局异常处理（界面线程异常记录 + 提示当前操作可能未完成、请刷新核对；后台线程异常写日志）；所有数据库访问参数化；SQLite 外键开启、合同/租金段/设置等多表写入用事务保证一致性；数据库 `user_version` 高于程序支持版本、或无版本的老库，拒绝启动并给出原因 |
| 高 DPI 显示 | `App.config` 启用运行时 DPI 感知（Win10 1703+ 为 PerMonitorV2、Win8.1 为 PerMonitor、Win7/8 回落 System DPI aware）；窗体按 96 DPI 设计基准等比缩放，125% / 150% / 175% / 200% 缩放下文字清晰、布局不裁剪；96 DPI 下保持原始设计尺寸 |

---

## 2. 解决方案结构

```
EnterpriseLedger\
├── build.cmd                                ★ 双击打开构建菜单（还原依赖 / 编译 Release x86 / x64 / 交付自检；x86 产物在 src\EnterpriseLedger\bin\x86\Release）
├── EnterpriseLedger.sln                     解决方案（Debug|x86、Release|x86）
├── README.md                                本文件
├── LICENSE
├── docs\
│   ├── 部署到Win7.md                         Win7 前置补丁、部署、自检与常见问题
│   └── 决策记录.md                           关键实现决策：需求取舍、构建/部署、高 DPI、审查修复、测试口径
├── scripts\
│   ├── build-release.ps1                     构建菜单脚本（PowerShell 实现，由 build.cmd 调用；支持 -Restore / -BuildX86 / -BuildX64 / -VerifyX86 / -VerifyX64）
│   └── verify-release.ps1                    交付前打包自检脚本（-Platform x86|x64，默认 x86）
├── src\
│   └── EnterpriseLedger\
│       ├── EnterpriseLedger.csproj           经典 csproj，net48，x86（默认）/ x64（可选），构建后 Win7 兼容性校验
│       ├── App.config                        supportedRuntime v4.0 / .NETFramework 4.8；WinForms 高 DPI 配置（DpiAwareness=PerMonitorV2）
│       ├── app.manifest                      Win7 supportedOS（不声明任何 DPI 节点，DPI 感知由 App.config 在运行时启用）
│       ├── NLog.config                       日志目标（程序目录\Logs\ledger-{shortdate}.log）
│       ├── Program.cs                        启动流程 + 全局异常处理
│       ├── Core\                             路径（AppPaths）、数据库连接/PRAGMA（DbContext）、
│       │                                     日志（Logger）、服务装配（AppServices）、业务异常
│       ├── Data\                             建库 / 迁移（DatabaseInitializer）、SQL 小工具
│       │   └── Repositories\                 9 个仓储（Floor/Room/Enterprise/Contract/ContractRoom/
│       │                                     RentSegment/Payment/VisitRecord/AppSetting）
│       ├── Models\                           纯数据模型、枚举、提醒/汇总 DTO、设置键
│       ├── Services\                         业务服务：Enterprise/Contract/RentSegment/Payment/Floor/Room/
│       │                                     Visit/Setting/Reminder/Summary/LedgerQuery/ExcelExport/
│       │                                     Backup/LogCleanup
│       ├── Sql\V1__init.sql                  全量 DDL（内嵌资源，user_version 迁移）
│       ├── UI\                               MainForm 及 12 个编辑 / 管理窗体、Theme 主题
│       └── Utils\                            金额格式化、日期校验、自然排序
└── tests\
    └── EnterpriseLedger.Tests\               单元测试 + STA 界面冒烟测试（xUnit，独立临时数据目录）
```

> 与实现计划中的范例目录略有差异：仓储统一放在 `Data\Repositories`，服务按实体拆分并集中在 `Services\`，`Settings` 逻辑在 `SettingService`；对外行为、DDL 与业务规则按计划实现。`UI\Theme.cs` 集中了配色与控件工厂，`UI\MainForm.cs` 为「左列表 + 右详情」主窗体。

---

## 3. 构建与测试（开发机）

本机开发环境（已实测）：

- Visual Studio：`D:\Microsoft Visual Studio\18\Community`
- MSBuild：`D:\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe`
- vstest：`D:\Microsoft Visual Studio\18\Community\Common7\IDE\Extensions\TestPlatform\vstest.console.exe`
- NuGet 镜像源（优先使用）：`https://repo.huaweicloud.com/repository/nuget/v3/index.json`

### 3.1 一键构建（双击 `build.cmd`，推荐）

在资源管理器中双击仓库根目录的 `build.cmd`（不是 `scripts\build-release.ps1`），弹出黑色窗口后先显示构建菜单：

```
  [1] 完整构建 x86（推荐）：还原依赖 → 编译 Release x86 → 交付自检
  [2] 完整构建 x64：还原依赖 → 编译 Release x64 → 交付自检
  [3] 完整构建 x86 + x64：还原依赖 → 依次编译两个平台 → 各自交付自检
  [4] 仅还原 NuGet 依赖
  [5] 仅编译 Release x86（跳过还原，成功后自动自检）
  [6] 仅编译 Release x64（跳过还原，成功后自动自检）
  [7] 仅编译 Release x86 + x64（跳过还原，成功后自动自检）
  [8] 仅运行交付自检（不再编译）
  [0] 退出
```

输入序号后回车即可（直接回车 = 1 完整构建 x86）。完成后看到绿色「编译成功！」/「依赖还原完成！」/「交付自检通过！」，按回车关闭窗口。

- 默认推荐产物：`src\EnterpriseLedger\bin\x86\Release\EnterpriseLedger.exe`，整个 `Release` 目录就是可拷走运行的绿色版。
- 可选 x64 产物：`src\EnterpriseLedger\bin\x64\Release\EnterpriseLedger.exe`（64 位进程）。**交付给 Win7 目标机仍建议使用 x86 产物**（x86 进程在 32/64 位 Windows 上都能运行）；x64 产物是可选项，未做 Win7 实机验证。

每一步会自动完成：定位 MSBuild（优先 vswhere，其次常见 VS 安装路径与 PATH，也可用环境变量 `MSBUILD_EXE` 指定）→ 还原 NuGet 依赖（优先华为云镜像，失败自动回退 `nuget.org`，也可用环境变量 `NUGET_SOURCE` 指定源）→ 以 `Release | x86` 或 `Release | x64` 重新生成 `EnterpriseLedger.csproj` → 运行 `scripts\verify-release.ps1 -Platform <平台>` 做交付自检 → 全过程写入 `build.log`（已在 `.gitignore` 中忽略）。失败时窗口会停留并显示原因，退出码非 0。

命令行 / CI 用法（不等待回车，可自由组合任务开关；**显式指定任务开关时只执行指定任务，不会自动还原**，编译成功后会自动对刚编译的平台运行交付自检）：

```powershell
.\build.cmd -NoPause                                 # 不带任务开关：旧默认完整 x86（还原 + 编译 + 自检）
.\build.cmd -NoPause -Restore                        # 仅还原 NuGet 依赖
.\build.cmd -NoPause -BuildX86                       # 仅编译 Release x86（跳过还原）+ 自检
.\build.cmd -NoPause -BuildX64                       # 仅编译 Release x64（跳过还原）+ 自检
.\build.cmd -NoPause -Restore -BuildX64              # 还原 + 编译 x64 + 自检
.\build.cmd -NoPause -Restore -BuildX86 -BuildX64    # 还原 + 同时编译 x86、x64 + 各自自检
.\build.cmd -NoPause -VerifyX86                      # 仅运行 x86 交付自检
.\build.cmd -NoPause -VerifyX64                      # 仅运行 x64 交付自检
.\build.cmd -NoPause -Menu                           # 强制显示菜单（可配合管道输入做脚本化测试）
.\build.cmd -NoMirror -NoPause                       # 旧默认完整 x86，还原直接使用 nuget.org
```

> 还原过一次后依赖已缓存在 `packages\`，所以「仅编译」可以跳过还原；删除过 `packages\`、`obj\` 或更换机器时，请先选「仅还原 NuGet 依赖」/「完整构建」，或在命令行加 `-Restore`。`-Menu` 不能与任务开关同时使用。

> **换行约定**：`build.cmd`、`scripts\build-release.ps1`、`scripts\verify-release.ps1` 在工作区为 CRLF（PowerShell 脚本另带 UTF-8 BOM，兼容 Windows PowerShell 5.1）；`.gitattributes` 以 `*.cmd text eol=crlf`、`*.bat text eol=crlf`、`*.ps1 text eol=crlf` 锁定，git 仓库内部统一按 LF 存储，任何平台检出到工作区都是可执行的 CRLF 版本。
>
> **编码说明**：中文 Windows 控制台默认是 GBK(936)，而 MSBuild 以 UTF-8 输出。`build.cmd` 进入时执行 `chcp 65001`，`build-release.ps1` / `verify-release.ps1` 也显式把 `[Console]::OutputEncoding`、`$OutputEncoding` 设为 UTF-8，因此在默认 GBK 控制台、英文控制台或把输出重定向到文件时，中文提示和 MSBuild 日志都不会乱码。

### 3.2 手动还原依赖（一键编译已自动完成）

```powershell
$msb = "D:\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe"
& $msb "EnterpriseLedger.sln" /t:Restore /p:Configuration=Release /p:Platform=x86 `
     /p:RestoreSources="https://repo.huaweicloud.com/repository/nuget/v3/index.json"
```

也可以在 Visual Studio 中打开 `EnterpriseLedger.sln`，选择 `Release | x86` 生成（NuGet 包还原由 IDE 完成）。

### 3.3 手动生成 Release x86 / x64

```powershell
& $msb "EnterpriseLedger.sln" /p:Configuration=Release /p:Platform=x86 /t:Build /v:minimal /nologo
```

- 输出：`src\EnterpriseLedger\bin\x86\Release\`（绿色文件夹，直接拷走即可运行）。
- 构建后目标 `VerifyWin7Compat` 会强制校验：目标框架 v4.8、PlatformTarget 为 x86 或 x64 且与 `Platform` 一致、`$(Platform)\SQLite.Interop.dll`（x86 为 `x86\SQLite.Interop.dll`，x64 为 `x64\SQLite.Interop.dll`）、`NLog.config`、全部依赖 DLL、`EnterpriseLedger.exe.config` 含 `bindingRedirect`、`app.manifest` 不含 `dpiAwareness`。任一条不满足构建直接失败。
- 高 DPI：`App.config` 的 `System.Windows.Forms.ApplicationConfigurationSection` 写入 `DpiAwareness=PerMonitorV2`（构建后进入 `EnterpriseLedger.exe.config`）；`app.manifest` 不写任何 DPI 节点。`Theme.ApplyForm` 在窗体首次显示前调用 `Theme.ScaleFormForDpi`，以当前 DPI 下字体实测尺寸还原 96 DPI 设计基准并交给 WinForms 的 `AutoScaleMode.Font` 机制递归缩放整棵控件树；随后 `Theme.ApplyDpiMetrics` 按实际缩放比补齐 WinForms 未自动缩放的附属指标（`SplitContainer` 的 `SplitterDistance` / `Panel1MinSize` / `Panel2MinSize`、`DataGridView` 的 `ColumnHeadersHeight` 与 `RowTemplate.Height`），并监听运行期 `DpiChanged` 做相对缩放。
- `CopyRbushSignedAlias` 会把包内实际文件名 `RBush.dll` 复制为清单要求的 `RBush.Signed.dll`。
- 可选 x64：`.\build.cmd -NoPause -Restore -BuildX64`，或 `& $msb "src\EnterpriseLedger\EnterpriseLedger.csproj" /p:Configuration=Release /p:Platform=x64 /t:Rebuild /v:minimal /nologo`；输出在 `src\EnterpriseLedger\bin\x64\Release\`。`EnterpriseLedger.sln` 仅包含 x86 配置，x64 由 csproj 的 `Release|x64` / `Debug|x64` 配置提供，构建脚本直接编译 csproj。
- 交付自检脚本可按平台运行：`powershell -ExecutionPolicy Bypass -File scripts\verify-release.ps1 -Platform x64`（x86 时为默认值，可不写）。

### 3.4 运行测试

```powershell
& "D:\Microsoft Visual Studio\18\Community\Common7\IDE\Extensions\TestPlatform\vstest.console.exe" `
    "tests\EnterpriseLedger.Tests\bin\x86\Release\net48\EnterpriseLedger.Tests.dll" `
    "/Logger:console;verbosity=normal"
```

- 测试类：`RentStatusTests`（状态机与边界）、`LedgerServiceTests`（DDL / 仓储 / 校验 / 房号占用 / 级联）、`ReminderAndSummaryTests`（提醒、跨年分次付款汇总）、`ExportTests`（四 Sheet 列名 / 样式 / 冻结 / 筛选 / 列宽 / 年度对账）、`BackupAndSettingsTests`（备份保留 / 手动备份 / 恢复 / 设置校验）、`LogCleanupTests`（32 MB 阈值与清理边界）、`DpiScalingTests`（DPI 配置与 96 DPI 不变性）、`UiSmokeTests`（在 STA 线程真实创建并显示主窗体与全部对话框，含选中切换、搜索筛选、特别需求自动保存、同企业多合同切换租金段）、`ReviewRegressionTests`（代码审查修复的 9 项回归：合同保存原子性、数据库版本守卫、迁移前备份、收款舍入、设置单事务、日志清理不删最新、年度收款边界、DPI 附属指标、提醒中心跳转）。当前共 **55** 个测试（46 个原有 + 9 个新增回归）。
- 测试使用独立的临时数据目录和临时数据库，不触碰程序运行目录下的真实数据；测试结束后自动清理。

---

## 4. 运行

1. 进入 `src\EnterpriseLedger\bin\x86\Release\`，双击 `EnterpriseLedger.exe`（或整个文件夹拷到任意可写目录，例如 `D:\企业台账\`）。
2. 首次启动自动创建 `Data\`、`Backup\`、`Logs\`、`Export\` 四个目录并建库；第二次及以后每次启动会先自动备份。
3. 启动时若存在提醒（交租提醒或合同到期提醒），会先弹出「提醒中心」；主窗体顶部状态栏始终汇总显示当前企业数、逾期笔数、待交笔数、合同将到期份数。
4. 主窗体：左侧为企业列表（搜索 + 状态下拉筛选 + 新增 / 编辑 / 删除 / 刷新 / 提醒按钮），右侧依次为「企业信息 + 特别需求」「合同列表」「租金段列表」「走访记录」。选中企业后右侧自动联动；同一企业有多份合同时，选中哪份合同，下方就显示哪份合同的租金段。
5. 导出：菜单「文件 → 导出 Excel」选择保存位置，默认文件名 `企业台账_yyyyMMdd_HHmmss.xlsx`；导出自带年度对账校验。

### 4.1 高 DPI 显示适配（文字清晰不模糊）

- 根因：清单里写 `dpiAware=true` 只让进程做“系统 DPI 感知”（Win10 上按系统缩放虚拟化或位图拉伸），并且各窗体尺寸是按 96 DPI 的像素硬编码，系统字体按磅值放大后会出现“字大了、框没大”的裁剪。
- 方案：`App.config` 声明 `DpiAwareness=PerMonitorV2`，由 WinForms 4.8 在运行时按系统版本设置进程 DPI 感知（Win10 1703+ → PerMonitorV2，Win8.1 → PerMonitor，Win7/8 → System DPI aware，Win7 可正常运行）；清单中不再放 DPI 节点（`dpiAwareness` 节点 Win7 不支持，构建校验仍会拦截）。
- 布局：所有窗体仍用 `Theme.ApplyForm` 的 `AutoScaleMode.Font` 与微软雅黑 9pt 设计字体；`Theme` 在窗体首次显示前（`Load`）调用 `ScaleFormForDpi`，把当前 DPI 的字体实测尺寸折算回 96 DPI 基准赋给 `AutoScaleDimensions`，WinForms 随即按 `当前DPI / 96` 递归缩放客户区、控件位置 / 大小 / 边距与最小尺寸。在 125% / 150% / 175% / 200% 缩放下整窗等比放大、文字按真实像素绘制，96 DPI 下完全不做缩放。
- 附属指标：WinForms 的 `ScaleControl` 不缩放 `SplitContainer` 的 `SplitterDistance` / `Panel1MinSize` / `Panel2MinSize`，也不缩放 `DataGridView` 的 `ColumnHeadersHeight` 与 `RowTemplate.Height`。`Theme` 在缩放后收集这些显式设置的值，按“缩放后值 ÷ 100% 基准值”的相对比例补齐缩放（自动行高/自动表头模式跳过）并做合法范围 clamp；运行期 `DpiChanged` 时按新旧 DPI 比例相对缩放，窗体 `Shown` 后若超出屏幕工作区会收进工作区，编辑对话框保留最小尺寸保证底部按钮可达。
- 已实测：本机 200%（192 DPI）下主窗体 2534×1529 物理像素、提醒中心 2026×1311，布局完整、文字清晰、表格行高与左栏宽度同步放大；进程 DPI 感知为 PerMonitor。回归测试 `DpiScalingTests` 守卫配置文件与 96 DPI 不变性，`ReviewRegressionTests.Theme_dpi_metrics_scale_splitcontainer_and_grid_dimensions` 守卫 200% 下 SplitContainer 与 DataGridView 指标缩放结果。

---

## 5. 关键业务规则

### 5.1 租金状态判定（顺序不可颠倒）

```
paid = RentSegment.AmountPaid   // 始终 = Payments 中该租金段 Amount 之和（C# decimal 聚合，不读租金段表字段）
① paid >= AmountDue                → Settled  已收讫（不提醒）
② paid > 0                         → Partial  部分付款（警示；若已过交租日，同时给出逾期天数）
③ daysToDue < 0                    → Overdue  逾期（警示，显示逾期天数）
④ daysToDue <= 提醒提前天数（默认 30）→ DueSoon 待交（提示，显示剩余天数）
⑤ 其他                             → NotDue   未到期（不提醒）
daysToDue = (DueDate.Date - DateTime.Today).Days
```

### 5.2 合同到期提醒（与交租提醒独立计算）

```
daysToEnd = (EndDate.Date - DateTime.Today).Days
daysToEnd > 提醒提前天数（默认 30） → 不提醒
daysToEnd >= 0  → 提示「还有 N 天到期」
daysToEnd < 0   → 警示「已过期 N 天」
```

### 5.3 年度收租汇总（方案 B）

按每笔收款的 `PayDate` 归年：`WHERE PayDate >= 'yyyy-01-01' AND PayDate < '(yyyy+1)-01-01'`（半开区间，参数化日期比较，同时兼容纯日期与带时间格式），C# `decimal` 逐笔累加（禁止 SQL `SUM` 浮点累加）。

验证用例：某租金段应收 12000，2025-12-20 收 6000、2026-01-05 收 6000 → 2025 年汇总 6000、2026 年汇总 6000。

### 5.4 房号占用一致性

- 合同关联房号时校验：同一房号同一时间只能被一份「现行」合同（`IsCurrent=1`，合同状态未结束）关联；由数据库层约束 + 服务层校验双重保证；合同到期结束后自动不再占用该房号，房号即可重新分配。
- 楼层面积：`已租面积 + 空置面积 = 楼层总面积`；出租率 = 已租面积 / 总面积（总面积为 0 时不除零）。

### 5.5 默认值

| 设置项 | 默认 | 有效范围 |
|---|---|---|
| 自动备份保留份数 `MaxAutoBackupCount` | 10 | 1–999 |
| 日志总量上限 `LogMaxTotalBytes` | 33554432（32 MB） | 1 MB–1024 MB（1048576–1073741824 字节） |
| 提醒提前天数 `RemindAdvanceDays` | 30 | 0–365 |

---

## 6. 数据库

- 文件：`Data\ledger.db`（与 exe 同目录），SQLite，`user_version` 管理迁移；当前 `V1__init.sql`（版本 1）。打开已有库时若 `user_version` 高于程序支持版本、或 `user_version=0` 但已存在业务表，程序拒绝启动并提示；确需迁移旧版本时先自动备份当前库为 `auto_*.db`，备份失败则中止迁移且不启动。
- 主要表：`Floor`、`Room`、`Enterprise`、`Contract`、`ContractRoom`、`RentSegment`、`Payment`、`VisitRecord`、`AppSetting`。
- 关键约束：金额字段用 `TEXT`/`decimal` 精确处理，外键级联 / 限制策略在 DDL 与服务层均有体现；`Payment` 对 `RentSegment` 外键 `ON DELETE CASCADE`（服务层在删除前额外给出确认）；`RentSegment` 没有实收字段。
- 索引：常用外键、日期、状态列均有索引（见 [V1__init.sql](src/EnterpriseLedger/Sql/V1__init.sql)）。

## 7. Excel 导出

| Sheet | 内容 |
|---|---|
| `明细` | 企业 / 合同 / 租金段 / 楼层房号合并后的明细行（金额、日期、状态、逾期或剩余天数等），逾期行浅红底深红字，待交行浅黄底 |
| `收款明细` | 每笔收款一行：企业、合同、租金所在期间、收款日期、金额、备注等 8 列，每年一笔“yyyy 年合计”行（加粗、金额数字格式） |
| `汇总` | 全楼 / 每层面积与出租率，以及按年收租总额（数字格式、加粗合计行、横向打印、表头行重复） |
| `走访记录` | 企业、走访日期、记录内容（内容单元格自动换行） |

样式：表头蓝底白字加粗、冻结首行、自动筛选、四周边框、显式列宽；明细、收款明细、走访记录都带筛选（汇总表不加筛选而是设置打印表头）。导出完成后程序会核对「收款明细」各年合计与「汇总」年度收租总额，不一致时给出提示并记录日志。

## 8. 备份与日志

- 备份目录 `Backup\`：`auto_yyyyMMdd_HHmmss.db`（自动，每次启动）、`manual_yyyyMMdd_HHmmss.db`（手动）、`auto_beforeRestore_yyyyMMdd_HHmmss.db`（恢复前自动备份当前库）。
- 自动备份按保留份数清理最旧的自动备份；手动备份和恢复前备份不参与清理。若数据库结构需要升级，迁移前先自动备份（此备份也计入 `auto_` 系列）；若同一次启动已生成迁移前备份，不再重复生成第二份。
- 恢复使用 SQLite 在线备份 API 将备份完整写回当前库，成功后提示重启程序；恢复前若当前库存在，先自动备份。
- 日志 `Logs\ledger-yyyy-MM-dd.log`，UTF-8，`Info` 级别起；启动时累计大小超过 `LogMaxTotalBytes`（默认 32 MB）则按最后修改时间从旧到新尝试删除，直至总量不超过阈值；最新一个日志文件（可能正在写入）任何情况下都不删除；某个旧文件删除失败（被占用）会记 Warn 并跳过，继续尝试下一个较旧文件。另有 `Logs\errors.log` 记录 NLog 自身内部错误。
- 启动日志包含：`OS = ...`、`64bit进程 = False`（x86）、`CLR = ...`、`TargetFramework = .NETFramework,Version=v4.8`，用于核对运行环境。

## 9. 需求默认决策

实现计划 §15.1 中的未决项按以下合理默认处理（如需调整可在后续版本变更）：

1. **押金归属**：合同级（`Contract.Deposit`）。
2. **走访记录结构**：多条记录（日期 + 内容），不是企业下一个大文本框。
3. **删除策略**：企业有合同时禁止删除；楼层有房号时禁止删除；房号被现行合同占用时禁止删除。合同、租金段属业务单据，允许删除：确认后合同在一个事务内级联删除其房号关联、收款流水、租金段；删除租金段确认后级联删除其收款流水（数据库外键 `ON DELETE CASCADE` + 服务层确认）。
4. **提醒已读**：不记录已读状态，每次启动 / 刷新重算。
5. **超收处理**：只弹确认不阻断，照实计入年度汇总、不倒扣。

## 10. 验证记录（本交付）

- Release | x86 与 Release | x64 构建成功（`VerifyWin7Compat` 均通过）；2026-12-26 代码审查修复后重新执行 Rebuild x86 成功。
- 构建菜单与命令行开关实测通过：删除 `src\EnterpriseLedger\bin`、`obj` 后，`build.cmd -NoPause`（旧默认完整 x86）与 `build.cmd -NoPause -Restore -BuildX64`（从干净状态仅还原 + 编译 x64）均可从镜像源还原、Rebuild 并完成各自 30 项交付自检；`-Restore` 单独还原、`-BuildX86`、`-Restore -BuildX86 -BuildX64`、`-VerifyX86`、`-VerifyX64` 以及 `-Menu` 各分支（直接回车默认完整 x86、退出、无效输入、仅自检）均实测退出码 0；x64 产物 PE 头为 0x8664；`build.log` 已生成（未纳入 git）。
- x64 产物 `bin\x64\Release\` 整目录复制到干净临时目录启动验证：进程存活、`Data\ledger.db` 自动创建（114,688 字节）、日志含「数据库迁移完成：user_version=1」「数据库初始化完成」，无 Error。
- 全部自动化测试通过（见第 3.4 节，共 **55** 个：46 个原有测试 + 9 个新增 `ReviewRegressionTests` 回归测试；原 46 个含 `DpiScalingTests` 2 个与 `UiSmokeTests` 8 个界面冒烟测试）。
- 高 DPI 实测（本机 2880×1800、200% 缩放 / 192 DPI）：进程 DPI 感知为 PerMonitor（`GetProcessDpiAwareness = 2`），用探针对 WinForms 真实窗口截图核对：主窗体 2534×1529、提醒中心 2026×1311 物理像素，控件 / 表格 / 按钮 / 状态栏完整等比放大、文字边缘锐利无模糊、无裁剪；自动化测试 55 项全通过（`dotnet test` 不适用于经典 csproj，使用 MSBuild 编译测试工程后经 vstest.console 运行）。
- 2026-12-26 全量代码审查（4 个只读审查子代理分别覆盖数据/服务、界面/对话框、主窗体/生命周期、规格与测试）发现的问题已修复并回归：合同保存同一事务、迁移前备份 + `user_version` 守卫、收款先舍入后校验、设置单事务、日志清理不误删最新文件、按年收款半开区间、提醒中心按最后聚焦表格跳转、特别需求/Ctrl+N 不丢脏文本、搜索筛选保留选中并防抖、高 DPI 附属指标与 DpiChanged、单价单位与助记符文案修正、异常提示文案修正；新增 9 个回归测试全通过（vstest：失败 0，通过 55，总计 55，21 s）。决策与理由见 [docs/决策记录.md](docs/决策记录.md) 第 4 节。
- 将 `bin\x86\Release\` 整目录复制到一个干净临时目录后启动验证：窗口标题「企业台账管理系统」正常、`Data\` `Backup\` `Logs\` `Export\` 自动创建、`Data\ledger.db` 初始化、首次运行日志包含 `64bit进程 = False` 与 `.NETFramework,Version=v4.8`、无 Error；第二次启动自动生成 `Backup\auto_*.db`。
- 交付路径 `D:\WorkBuddyWorkspace\EnterpriseLedger\` 包含完整解决方案、`src\EnterpriseLedger\bin\x86\Release\` 构建产物、`docs\部署到Win7.md` 与 `docs\决策记录.md`。
- **未完成的环境验证**：Win7 实机启动（本机为 Windows 11，无 Win7 环境）。请按 [docs/部署到Win7.md](docs/部署到Win7.md) 的「首次启动自检」在目标 Win7 SP1 机器上确认 `OS = Microsoft Windows NT 6.1.7601 Service Pack 1` 与 `64bit进程 = False`。
- 可选 x64 产物未在 Win7 x64 实机验证；交付 Win7 仍建议使用经过验证的 x86 产物。
