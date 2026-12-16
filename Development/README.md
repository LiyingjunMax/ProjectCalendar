# ProjectCalendar 开发指南

[项目首页](../README.md) · [使用说明](使用说明.txt) · [更新日志](../CHANGELOG.md)

工程文件为 [ProjectCalendar.csproj](ProjectCalendar.csproj)，使用 C# 7.3、WPF 和 .NET Framework 4.8。以下 PowerShell 命令均从**仓库根目录**运行，根目录下应能看到 `build.ps1` 和 `Development`。

`main` 分支保存源码和模板，`release` 分支保存 Windows 运行文件。当前稳定版是 [2.6.1](https://github.com/LiyingjunMax/ProjectCalendar/tree/v2.6.1)。

## 获取与构建

准备 Windows 10 22H2 或更高版本、Windows PowerShell 5.1 或 PowerShell 7、Visual Studio 2022 或 Build Tools。安装 .NET 桌面开发工具，确认具备 MSBuild、Roslyn C# 编译器和 .NET Framework 4.8 Targeting Pack。

```powershell
git clone https://github.com/LiyingjunMax/ProjectCalendar.git
Set-Location -LiteralPath .\ProjectCalendar
.\build.ps1 -Package
```

已有本地源码时，在含有 `build.ps1` 的目录执行最后一行即可。打包成功后，双击 `Release\项目日历.exe`。已有日历运行时，再次启动会唤出已有实例。测试另一份程序前，请先从托盘退出当前实例，并在设置中确认当前选择的文件，避免操作真实排期。

| 命令 | 用途 |
| --- | --- |
| `.\build.ps1` | 编译程序到 `Development\bin\Release` |
| `.\build.ps1 -Test` | 编译程序和测试可执行文件，运行逻辑、文件读写和 WPF 交互测试 |
| `.\build.ps1 -Package` | 运行上述测试，通过后更新本机运行目录、压缩包及预览图 |
| `.\Development\Native\_Checks\Run.ps1` | 单独检查桌面层级、鼠标穿透、移动缩放和显示器边界 |

[构建脚本](../build.ps1) 通过 `vswhere.exe` 或 `PATH` 定位 MSBuild。它先检查 `Development\lib` 和当前用户的 NuGet 缓存，缺少依赖时从 NuGet 下载 Open XML SDK 2.16.0。脚本校验下载包和 DLL 的 SHA-256。离线构建可预先在 `Development\lib` 放入相同版本的 `net46\DocumentFormat.OpenXml.dll`。

## 代码导航

| 位置 | 职责 |
| --- | --- |
| [App](App/) | 启动和单实例、托盘菜单、本机偏好、待办存储与刷新 |
| [Core](Core/) | 解析 Excel、版本与节点选择、工作日、农历和节气 |
| [UI](UI/) | 桌面组件、月历、日期底色、待办、托盘弹窗和设置 |
| [Native](Native/) | Win32 窗口层级、交互区域、多显示器定位和 DPI 适配 |
| [Template](Template/) | 团队排期、个人节点两份示例工作簿及重建脚本 |
| [Tests](Tests/) | 测试入口、样例数据、界面交互及渲染检查 |
| [Build](Build/) · [Assets](Assets/) | 发布脚本、多尺寸图标及其生成工具 |

## 两份工作簿如何协作

| 工作簿 | 允许的业务工作表 | 提供的数据 |
| --- | --- | --- |
| [团队排期.xlsx](Template/团队排期.xlsx) | 版本排期、休假调班、自定义节点（可选） | 版本起止日期、四个发布节点、出勤调整、团队活动和底色 |
| [个人节点.xlsx](Template/个人节点.xlsx) | 其他节点 | 个人事项、所属版本、备注、日期底色 |

[Preferences](App/Preferences.cs) 分别保存两条路径，默认指向程序目录。选择文件时先按角色校验工作簿，成功后才更换路径。两项不能使用同一文件。团队表可有两页或三页，但不得混入个人页「其他节点」。2.2.0 及更早的合表需先按[旧表迁移](../README.md#旧表迁移)分开。

[ScheduleStore](App/ScheduleStore.cs) 独立跟踪两份文件的变化，并用定时检查处理替换保存。一份文件读取失败时，保留它在本次运行中的最近有效快照，另一份照常更新。团队使用 SVN 时只需选择本地工作副本中的团队表。日历不执行检出、更新、提交等操作，构建和运行均不依赖 SVN 客户端。

[Schedule.Merge](Core/Schedule.cs) 在内存中合并版本、出勤规则、团队活动和个人事项。同日节点全部保留。「所属版本」按名称匹配，匹配后显示在托盘的版本列表中，未匹配的事项仍按日期展示。团队活动不参与四个版本节点的倒计时、个人待办或出勤计算。

2.6.0 中，[PersonalVersionList](App/PersonalVersionList.cs) 在团队版本变化后自动更新个人表的「所属版本」下拉。选项取团队「版本排期」的完整版本名称。个人表保留一个隐藏的辅助页「日历版本列表」，从 A1 起每行写一个名称，工作簿级命名区域 `ProjectCalendarVersions` 指向这段数据。「其他节点」按第 5 行表头定位「所属版本」，从第 6 行起应用允许留空的列表验证。两份工作簿不建立外部链接。

同步只维护上述辅助列表、命名区域和下拉规则。个人表关闭且可写时才写入。程序先在副本中修改，替换前再次检查文件占用和原始内容。保留已有节点、旧版「负责人」列和其他用户列。测试时请使用临时工作簿和临时的待办状态文件。

两张节点页各自取同一天最后一次明确指定的底色。显示时依次使用个人指定、团队指定、自动配色。「无底色」也算明确指定。团队自定义节点默认粉色，个人节点默认紫色。

[WeeklyTodos](App/WeeklyTodos.cs) 按本机日期划分个人事项。2.6.1 的「本周工作节点」先列出本周一之前未完成的事项，再列本周一至周日的全部事项。「剩余工作节点」只含下周一及以后的未完成事项。两页按原日期升序排列，同日保持工作表顺序。勾选记录由个人表路径、节点日期、名称、所属版本、负责人（旧表）、备注和重复次序识别。单独修改日期底色或切换团队表路径会保留勾选。

[TodoView](UI/TodoView.cs) 将早于今天且未完成的事项日期标红。勾选跨周待办或剩余页事项后移除该项，点「撤销」可恢复当前页最近移除的一项。本周内的事项完成后保留删除线。填写所属版本或备注后，点行末「！」可查看已填内容。

## 本机诊断日志（2.6.1）

右键托盘图标，选「打开日志文件夹」。`%LOCALAPPDATA%\ProjectCalendar\Logs\calendar.log` 记录时间、程序版本、进程 ID、启动、退出、系统会话结束请求以及异常类型和调用栈。按时间与进程 ID 核对同一次运行的事件。只有会话结束请求无法确认实际退出，缺少退出记录也不能断定崩溃。

日志只在本机保存，约 1 MiB 时轮换，保留一份 `.old` 备份。不记录任务内容、备注或工作簿路径。

## 桌面月历交互

[DesktopWheel](Native/DesktopWheel.cs) 仅在指针悬停于可见月历时启用滚轮监听，离开或被其他窗口盖住时释放监听。普通窗口消息和原生回调都交给 [DesktopMonths](UI/DesktopMonths.cs) 处理。相邻输入间隔小于 120 毫秒时归为一次滚动，首尾档位用 32 毫秒确认方向，过滤滚轮回弹。

[MonthOverview](UI/MonthOverview.cs) 负责多月布局。显示月数保存在本机设置里。用 [MultiMonthTests](Tests/MultiMonthTests.cs) 检查跨批次滚动、跨年选择、六行月份和缩放后的选中框。

## 验证

- `-Test` 使用临时文件模拟保存、损坏、恢复和文件替换。WPF 渲染图输出到 `Development\bin\Test\preview`。修改布局后检查缩放边界、浅色壁纸、日期圈选和待办翻页。
- 验收双表时，在临时目录交换选择团队表和个人表，再尝试旧合表，确认失败后路径不变。让一份文件暂时无法读取，修改另一份，检查其数据能更新。恢复异常文件后，确认两个视图重新显示最新内容。改变团队表路径时核对个人待办的勾选。
- 在个人表打乱填写上上周、上周日、本周一、本周日和下周一的事项，加入两条同日事项。核对跨周置顶、逾期红字、周日与下周一分列两页、同日排序和翻页。勾选后检查本周事项保留删除线，两页各自可撤销最近一次移除。分别测试只填所属版本、只填备注、两者都填和都留空时的「！」按钮与浮窗。
- 验证版本下拉时，在个人表打开期间更新团队版本，确认个人文件未被覆盖。关闭文件并等日历同步后，重新打开个人表，检查能否选择完整版本名称或留空，确认日期、备注、日期底色和已有版本值保持原样。用含「负责人」及自建列的旧表重复检查。
- 验证团队活动时，先载入旧两页团队表，再从新模板单独复制「自定义节点」页。填写团建日、备注和所属版本，与个人事项安排在同一天。检查托盘详情、版本列表和底色优先级，确认个人待办数量、版本倒计时和工作日数不因团建日而改变。
- 检查单色日历托盘图标、右键菜单和弹窗底部的两个打开入口。设置顶部两项应能分别选择文件、打开工作簿、打开文件夹。桌面与托盘月历在浏览其他日期或月份时显示白底「回到今天」，返回后按钮隐藏。
- 原生检查需要已登录的 Windows 图形桌面，独立于 `-Test` 和 `-Package`。运行时会短暂创建测试窗口。传入 `-Clear` 可测透明背景，`-Glass` 可测磨砂。两种光学测试都要求主屏缩放为 100%，磨砂测试还需 Windows 10 开启透明效果。
- 更新假期时，在 [WorkCalendar.cs](Core/WorkCalendar.cs) 补充放假、调休和年份范围，并核对 [CoreTests.cs](Tests/CoreTests.cs) 的跨年、补班与公司覆盖用例。工作日区间包含起日，截止日不计。同步修改模板提示、首页与使用说明中的覆盖年份及数据来源。

## 维护模板

构建和测试直接读取两份示例工作簿，无需安装 Excel、Python 或 Node.js。保留各工作表的第 5 行表头，从第 6 行写入示例值。团队「自定义节点」保留 B 至 G 列，依次为日期、节点名称、所属版本、负责人、备注、日期底色。新版个人「其他节点」去掉「负责人」，B 至 F 列依次为日期、节点名称、所属版本、备注、日期底色。D 列按文本处理。旧版六列个人表和两页团队表仍可读取。变更列名时一并检查 [ExcelScheduleReader.cs](Core/ExcelScheduleReader.cs)、示例、测试断言和使用说明。

仅在需要从脚本重建模板时使用 [workbook.mjs](Template/workbook.mjs) 与 [build.py](Template/build.py)。生成器依赖配套的 Python、Node.js、`@oai/artifact-tool` 和电子表格校验工具。可通过 `CODEX_SPREADSHEET_TOOLS` 指定 `container_tools` 目录。使用该环境的 Python 从仓库根目录执行 `python .\Development\Template\build.py`，该命令会覆盖仓库内的两份示例工作簿。示例仅使用虚构数据。

## 制作发布包

1. 核对 [程序集版本](App/AssemblyInfo.cs)、[使用说明](使用说明.txt) 和[更新日志](../CHANGELOG.md)。若界面变化，从通过测试的样例图中选择预览，人工检查后更新 [docs/images](../docs/images/)。
2. 如果本机 `Release` 的程序或 DLL 需要替换，先从托盘退出。运行 `.\build.ps1 -Package`，再独立运行原生检查。
3. 核对下表中的产物。确认 Windows 包内仅有两份公开模板，且团队表不含个人页。在空目录解压并验证首次启动、两表独立刷新、日期跳转和勾选待办。在另一空目录解压源码包，运行 `.\build.ps1 -Test` 确认可以独立构建。
4. 本地打包不会推送或发布。验收通过后，提交前检查 `git status --short` 和 `git diff --cached --stat`。确认仅包含源码、公开示例及文档素材。正式发布时从 `Packages` 选择附件，避免直接打包个人运行目录。

| 生成位置 | 内容 |
| --- | --- |
| `Release` | 本机运行目录。按文件补齐缺少的模板，保留已存在的工作簿 |
| `Packages\项目日历-Windows.zip` | 程序、Open XML DLL、两份示例工作簿、使用说明和第三方许可 |
| `Packages\项目日历-源代码.zip` | 可独立构建的工程、测试、两份示例、根脚本与文档 |
| `Preview` | 供本机查看的测试预览图 |

[发布脚本](Build/Publish.ps1) 用单独的文件清单生成两份 ZIP。新增目录、脚本或文档资源时，同步检查源码包的收录范围。两个压缩包都从 `Development\Template` 取示例表。请勿将个人排期、备份、设置或待办记录加入版本库。
