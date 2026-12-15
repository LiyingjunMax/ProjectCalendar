# ProjectCalendar 开发指南

[项目首页](../README.md) · [使用说明](使用说明.txt) · [更新日志](../CHANGELOG.md)

工程文件为 [ProjectCalendar.csproj](ProjectCalendar.csproj)，使用 C# 7.3、WPF 和 .NET Framework 4.8。以下 PowerShell 命令均从**仓库根目录**运行，根目录下应能看到 `build.ps1` 和 `Development`。

## 获取与构建

准备 Windows 10 22H2 或更高版本、Windows PowerShell 5.1 或 PowerShell 7、Visual Studio 2022 或 Build Tools。安装 .NET 桌面开发工具，确认具备 MSBuild、Roslyn C# 编译器和 .NET Framework 4.8 Targeting Pack。

```powershell
git clone https://github.com/LiyingjunMax/ProjectCalendar.git
Set-Location -LiteralPath .\ProjectCalendar
.\build.ps1 -Package
```

用源码 ZIP 时，解压后在含有 `build.ps1` 的目录执行最后一行。打包成功后，双击 `Release\项目日历.exe`。已有日历运行时，再次启动会唤出已有实例。测试另一份程序前，请先从托盘退出当前实例。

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
| [Template](Template/) | 示例工作簿和重建脚本 |
| [Tests](Tests/) | 测试入口、样例数据、界面交互及渲染检查 |
| [Build](Build/) · [Assets](Assets/) | 发布脚本、多尺寸图标及其生成工具 |

[ScheduleStore](App/ScheduleStore.cs) 监控文件变化，并用定时检查处理替换保存。后台读取的最新有效快照交给桌面和托盘共用。读取失败时保留上次成功的快照。

[WeeklyTodos](App/WeeklyTodos.cs) 根据排期表路径、节点日期、名称、所属版本、负责人、备注和重复次序识别事项。单独修改日期底色会保留勾选状态。测试请使用临时副本，避免碰到个人工作簿和本机状态文件。

## 验证

- `-Test` 使用临时文件模拟保存、损坏、恢复和文件替换。WPF 渲染图输出到 `Development\bin\Test\preview`。修改布局后检查缩放边界、浅色壁纸、日期圈选和待办翻页。
- 原生检查需要已登录的 Windows 图形桌面，独立于 `-Test` 和 `-Package`。运行时会短暂创建测试窗口。传入 `-Clear` 可测透明背景，`-Glass` 可测磨砂。两种光学测试都要求主屏缩放为 100%，磨砂测试还需 Windows 10 开启透明效果。
- 更新假期时，在 [WorkCalendar.cs](Core/WorkCalendar.cs) 补充放假、调休和年份范围，并核对 [CoreTests.cs](Tests/CoreTests.cs) 的跨年、补班与公司覆盖用例。工作日区间包含起日，截止日不计。同步修改模板提示、首页与使用说明中的覆盖年份及数据来源。

## 维护模板

构建和测试直接读取[示例工作簿](Template/项目日历.xlsx)，无需安装 Excel、Python 或 Node.js。请保留第 5 行表头和三张工作表。变更列名时一并检查 [ExcelScheduleReader.cs](Core/ExcelScheduleReader.cs)、示例、测试断言和使用说明。

仅在需要从脚本重建模板时使用 [workbook.mjs](Template/workbook.mjs) 与 [build.py](Template/build.py)。生成器依赖配套的 Python、Node.js、`@oai/artifact-tool` 和电子表格校验工具。可通过 `CODEX_SPREADSHEET_TOOLS` 指定 `container_tools` 目录。使用该环境的 Python 从仓库根目录执行 `python .\Development\Template\build.py`，该命令会覆盖仓库内的示例工作簿。示例仅使用虚构数据。

## 制作发布包

1. 核对 [程序集版本](App/AssemblyInfo.cs)、[使用说明](使用说明.txt) 和[更新日志](../CHANGELOG.md)。若界面变化，从通过测试的样例图中选择预览，人工检查后更新 [docs/images](../docs/images/)。
2. 如果本机 `Release` 的程序或 DLL 需要替换，先从托盘退出。运行 `.\build.ps1 -Package`，再独立运行原生检查。
3. 核对下表中的产物。在空目录解压 Windows 包，验证首次启动、打开示例表、保存刷新、日期跳转和勾选待办。在另一空目录解压源码包，运行 `.\build.ps1 -Test` 确认可以独立构建。
4. 提交前检查 `git status --short` 和 `git diff --cached --stat`。确认仅包含源码、公开示例及文档素材。发布 GitHub Release 时从 `Packages` 选择附件，避免直接打包个人运行目录。

| 生成位置 | 内容 |
| --- | --- |
| `Release` | 本机运行目录。首次生成时复制示例表，后续保留已有排期表 |
| `Packages\项目日历-Windows.zip` | 程序、Open XML DLL、示例工作簿、使用说明和第三方许可 |
| `Packages\项目日历-源代码.zip` | 可独立构建的工程、测试、示例、根脚本与文档 |
| `Preview` | 供本机查看的测试预览图 |

[发布脚本](Build/Publish.ps1) 用单独的文件清单生成两份 ZIP。新增目录、脚本或文档资源时，同步检查源码包的收录范围。两个压缩包都从 `Development\Template` 取示例表。请勿将个人排期、备份、设置或待办记录加入版本库。
