# CKYTODO

CKYTODO 是一款 Windows 桌面待办应用。你可以给任务和整个清单分别设定截止日期，在月历里查看当天要做什么，或按 `Win + D` 看桌面上的待办小组件。数据保存在本机，离线也能用。

**[下载 Windows 安装包](https://github.com/JerryPhoenixCKY/CKYTODO/releases/latest/download/CKYTODO-Setup.msi)** · [所有版本及 SHA-256 校验值](https://github.com/JerryPhoenixCKY/CKYTODO/releases)

![CKYTODO 的日历和当天事项](docs/screenshots/calendar.png)

## 开始使用

1. 运行 `CKYTODO-Setup.msi`。安装程序会在当前用户的桌面创建「CKYTODO」和「CKYTODO 小组件」两个快捷方式。
2. 双击「CKYTODO」新建任务。可以选择清单、优先级、日期和具体时间，也可以添加子步骤、标签、备注、重复规则和提前提醒。
3. 双击「CKYTODO 小组件」在当前屏幕显示桌面待办。拖动顶部可调整位置。其他应用会显示在它上方。
4. 关闭主窗口后，小组件和提醒会在后台继续运行。在系统托盘右键点击 CKYTODO 图标可完全退出。希望登录后自动运行，可以在「设置 → 桌面与启动」开启登录启动。

## 可调设置

| 设置页 | 可以调整的内容 |
| --- | --- |
| 工作区 | 字体大小（85%、100%、115%、130%、150%）、启动视图、默认排序、紧凑任务行、每周第一天、日历是否显示已完成任务与清单截止日期 |
| 任务与提醒 | 新任务的默认清单、重要程度、截止日期、提前提醒，任务提醒总开关，以及全天任务的提醒基准小时 |
| 桌面与启动 | 小组件显隐、显示 1–10 项、日期范围、仅看重要和紧急任务、清单截止日期显隐，以及登录启动 |
| 数据与字体 | 导出备份、恢复备份、打开数据目录、导入本机乐米像素体 |

在「设置 → 工作区」选一个字号即可预览。主窗口、设置、任务和清单编辑器，以及桌面小组件都会使用这个比例。字号会随偏好一起保存和备份，默认是 100%。

从「今天」或日历中新建任务时，日期跟随当前视图。从具体清单中新建时，任务进入该清单。其他入口使用你设置的新任务默认值。

![CKYTODO 设置](docs/screenshots/settings.png)

## 数据与字体

待办文件和自动备份位于 `%LOCALAPPDATA%\Dayfold`。此目录名称用于兼容早期版本。手动备份包含任务、清单和应用偏好，恢复前会先保留当前数据的副本。旧版 `.dayfold` 备份也可以导入。

应用会优先使用本机的乐米像素体，缺少字形时回退到 Windows 字体。你可以使用已安装的字体，或在「设置 → 数据与字体」中导入自己的 TTF 文件，退出并重启后生效。发布包仅包含应用和图标。字体由杭州乐米网络科技有限公司提供。[乐米字体官网](https://font.leminet.cn/)

## 从源码构建

在装有 .NET Framework 4.8 的 Windows 桌面中，用 PowerShell 从仓库根目录运行：

```powershell
.\build\build.ps1
.\tests\check.ps1
```

程序生成在 `release\CKYTODO.exe`。桌面和小组件集成测试需要交互式 Windows 会话和 Explorer。生成 MSI 还需要 WiX Toolset 3.14，将它的 `bin` 加入 PATH 后执行：

```powershell
.\build\build.ps1 -Package
```
