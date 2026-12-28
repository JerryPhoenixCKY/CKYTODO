# <img src="assets/CKYTODO.png" width="42" alt=""> CKYTODO

**简体中文** · [English](README.en.md)　|　**v1.26.0** · Windows 10 / 11 · macOS 13+（Apple Silicon）

把课表、会议和待办放在同一张日历上。**CKYTODO** 是一款本地保存数据的桌面应用。你可以在电脑上离线整理任务，回到桌面用小组件查看下一项安排，也可以接入自己的语音和 AI 服务，口述一段话生成可编辑的任务草稿。

**[下载 Windows 安装包 · MSI](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/CKYTODO-Setup.msi)**　·　**[下载 Mac 版 · Apple Silicon DMG](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/CKYTODO-macOS-arm64.dmg)**　·　[Windows 单文件版](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/CKYTODO.exe)

[更新说明](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.26.0) · [SHA-256 校验值](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/SHA256SUMS.txt) · [原生构建与测试](https://github.com/JerryPhoenixCKY/CKYTODO/actions/runs/52197759712) · [历史版本](https://github.com/JerryPhoenixCKY/CKYTODO/releases)

[安装](#安装与启动) · [账号](#本机账号与离线空间) · [清单与任务](#清单与任务) · [回收站](#批量删除与回收站) · [语音输入](#语音输入) · [日历与课表](#日历与课表) · [重复与提醒](#重复与提醒) · [桌面小组件](#桌面小组件) · [界面与设置](#界面与设置) · [数据迁移](#备份与迁移) · [自定义字体](#自定义界面字体) · [开发历程](#开发历程)

![Windows 香芋紫主题。今天有四项任务，已完成一项，右边的迷你日历标出临近的截止日。](docs/screenshots/today.png)

**v1.26.0 更新**　登录页换上了抱着清单的像素猫。Windows 和 Mac 现在都能从 24 个头像里挑选角色，已有账号和离线空间也能随时更换。

## 安装与启动

| 平台 | 第一次使用 | 如何找到正在运行的应用 |
| --- | --- | --- |
| [Mac · Apple Silicon](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/CKYTODO-macOS-arm64.dmg) | 仅支持 Apple Silicon（M 系列芯片），最低 macOS 13 Ventura。打开 DMG，把 CKYTODO 拖至「应用程序」，弹出镜像，再从「应用程序」启动。 | 点击菜单栏的 CKYTODO 图标，打开主窗口或显示桌面卡片。`⌘ Q` 完全退出。 |
| [Windows 安装版](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/CKYTODO-Setup.msi) | Windows 10 / 11，需 .NET Framework 4.8 或以上。运行 MSI 后，桌面会出现「CKYTODO」和「CKYTODO 小组件」两个快捷方式。 | 从系统托盘打开主窗口或退出。双击小组件快捷方式可把卡片带回当前屏幕。 |
| [Windows 单文件版](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/CKYTODO.exe) | 直接运行 EXE。需要桌面快捷方式时选择 MSI。 | 与安装版共用当前用户的本地数据目录。 |

**Mac 首次打开**　此版本采用临时签名，尚未经过 Apple 公证。如果系统提示无法验证开发者，请先核对下载来源和校验值，再参照 [Apple 的单个应用打开说明](https://support.apple.com/zh-cn/102445)。通知、麦克风与登录启动均受本机权限控制。

**切换语言**　进入「设置 → 工作区 → 界面语言」，选择「简体中文」「繁體中文」或「English」。也可以在 Mac 按 `⌘ ,` 打开设置。切换后主窗口、日历、编辑器、小组件与提醒同步更新。任务内容、笔记、自定义清单名称和导入的日程保持原文。[查看繁體中文設定](docs/screenshots/settings-hant.png)

<details>
<summary>如何核对安装包完整性</summary>

在下载目录运行对应命令，核对输出与 [SHA256SUMS.txt](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/SHA256SUMS.txt) 中同名文件的值。

- Windows PowerShell　`Get-FileHash -LiteralPath .\CKYTODO-Setup.msi -Algorithm SHA256`
- macOS 终端　`shasum -a 256 CKYTODO-macOS-arm64.dmg`

</details>

### Mac 主窗口

![Mac 版暮云蓝主题。左侧切换工作空间和清单，中间显示今日进度与任务，右侧是日历和即将截止的事项。](docs/screenshots/mac-today.png)

图中使用示例任务和课表。Mac 配图取自应用前端预览，语音演示使用模拟录音和示例识别结果。

## 本机账号与离线空间

| Windows 登录 | Mac 注册 | 账号面板 |
| --- | --- | --- |
| <img src="docs/screenshots/account-login.png" width="320" alt="登录本机账号，或进入原有离线空间"> | <img src="docs/screenshots/mac-account.png" width="320" alt="在 Mac 创建账号时选择像素头像"> | <img src="docs/screenshots/account-profile.png" width="255" alt="用户名、头像、保存位置和切换入口"> |

1. **第一次使用**　选择「注册本机账号」，挑一个头像，输入用户名和至少 8 位的密码，再确认密码。点眼睛可以检查输入，切到其他窗口时密码会重新隐藏。每个本机账号单独保存任务、日历、回收站、自动备份和偏好。
2. **找回旧版数据**　升级前的任务仍在「离线空间」，无需密码。新账号从空白清单开始。要把原有任务带入账号，可在离线空间导出备份，再登录目标账号恢复。恢复会替换目标空间的当前任务，旧空间仍保留原件。
3. **切换使用者**　点击左侧栏最下方的头像和用户名，选择退出并切换账号。收起侧栏时入口保留头像。关掉主窗口可能只会隐藏应用，在共享电脑上离开前请主动退出账号。
4. **更换头像**　点左侧栏底部的头像。Windows 上再点「更换头像」，Mac 上可以直接挑选。用左右箭头翻页，点骰子随机选一个，看到绿色勾后点「保存头像」。关闭面板会放弃未保存的选择。每个账号和离线空间分别记住自己的头像。

| 经典伙伴、动物乐园、点心时间、奇幻星球 | 更换头像 |
| --- | --- |
| <img src="docs/screenshots/avatars.png" width="445" alt="四组共 24 个像素头像，包括小猫、水豚、布丁和小龙"> | <img src="docs/screenshots/account-picker.png" width="390" alt="在奇幻星球一组中选中小龙，预览后保存"> |

本机账号可离线使用，无法跨电脑登录或在线找回密码。登录保护应用内的访问，本地数据文件和导出的备份未加密。多人共用电脑时建议使用各自的系统用户，妥善保存备份。离线空间对同一系统用户开放。

**云登录暂未开放。** 当前发布版不会把账号数据上传到云端。Google、Apple、微信、Facebook 和手机验证码入口会在服务配置后按需启用。微信需要支持微信扫码的身份服务，手机号需要短信通道。维护者可查看[云端配置和验证步骤](supabase/README.md)。

## 清单与任务

**先记下要做的事。** 点击「新建任务」或按 `Ctrl + N` / `⌘ N`，只填标题就可以保存。暂时不知道怎么分类时放进「收集箱」。从某个清单进入编辑器会带入该清单，从日历新建则会带入选中日期。

| 想做什么 | 在哪里操作 |
| --- | --- |
| 安排今天 | 「今日待办」分开列出逾期、今天截止和已完成的事项。进度卡按今天到期的任务计算，勾选后即时更新。 |
| 提前安排一周 | 打开「未来七天」，或在右侧日历点选某天。绿色标记表示当天有未完成的截止事项。 |
| 先看最重要的事 | 任务可以标为普通、重要、紧急。「重要任务」集中显示未完成的重要和紧急任务。列表还可以按截止时间、重要程度或创建时间排序。 |
| 拆分大任务 | 在「子步骤」逐项记录和勾选，例如「标注图表」「核对误差分析」。任务行会显示完成数。备注可分行，标签可以跨清单使用。 |
| 区分个人与项目 | 在「我的清单」旁点加号，选择十种预设色之一，或在 Windows 填六位色号、在 Mac 用取色器。保存前可以还原原色。 |
| 设置两层截止日期 | 例如「提交实验报告」17:00 截止，所属的「实验项目」清单 18:00 截止。日历分别显示两项，改动其中一项会保留另一项的时间。 |

| 清单的颜色与截止时间 | 组合搜索 |
| --- | --- |
| <img src="docs/screenshots/list-colors.png" width="350" alt="编辑实验项目清单的颜色和截止日期"> | <img src="docs/screenshots/search.png" width="500" alt="在多个字段查找关键字，结果显示命中的子步骤"> |

**找回一个细节。** 按 `Ctrl + F` / `⌘ F`，用空格分隔关键词。输入「学习 误差分析」可以同时匹配清单名和子步骤。搜索也覆盖任务标题、标签和备注，即使隐藏了标签仍然可以搜索。

**撤销勾选。** 在主窗口勾选或重新打开任务后，有 **8 秒**可点「撤销」。如果刚生成了下一次重复任务，撤销会一并移除该副本并恢复原有小组件顺序。切换视图、改动搜索或保存其他更改会结束这次撤销机会。关闭有改动的编辑器时可选择继续编辑。删除自建清单会把所含任务移回收集箱。

### 批量删除与回收站

进入「已完成 → 批量删除」，逐项勾选，或点「全选」选中所有分页。核对数量后确认移入回收站。批量操作只处理已完成的任务，保留后续尚未完成的重复任务、清单截止日期和导入的日程。

![跨页选择已完成的任务。工具栏可全选、取消或移入回收站。](docs/screenshots/bulk-delete.png)

在「设置 → 回收站」可以查看剩余时间，逐项或全部还原，也可以确认后彻底删除。还原会保留完成状态、子步骤、备注和截止时间。原清单已删除时，任务会回到收集箱。

单条和批量删除都从移入回收站时起保留 **30 天**。到期自动彻底删除，应用关闭期间到期的任务会在下次启动时清理。手动导出的备份和离线副本不含回收站。之前已导出的文件不受影响。

<p align="center"><img src="docs/screenshots/trash.png" width="560" alt="回收站显示任务所在清单、完成状态、剩余时间与还原入口"></p>

## 语音输入

打开「新建任务」，点击任务名称框右端的麦克风。录音时，下方只提示可以口述的七项内容，可以按任意顺序说，也可以只说其中几项。没有配置 API 时，浮窗会提供直达设置的链接。手动记录任务无需 API。

<img src="docs/screenshots/voice-guide.png" width="430" alt="Windows 录音浮窗，显示计时、取消以及任务、清单、重要程度、时间、重复、提醒、子步骤">

| Mac 录音提示 | 停止后核对草稿 |
| --- | --- |
| <img src="docs/screenshots/mac-mic.png" width="420" alt="Mac 任务名称框下的录音提示和停止按钮"> | <img src="docs/screenshots/mac-draft.png" width="355" alt="Mac 任务草稿，包括清单、紧急程度、周一重复、提前提醒和两个子步骤"> |

1. **说出一项任务。** 可以一次讲完内容、清单、地点、时间、重复周期、优先级、提醒、步骤和标签。支持普通话和英语的转写模型能自动识别语言，无需先切换界面。比如「学习清单」「學習清單」和 “Study list” 都能匹配默认学习清单。
2. **再点一次停止并处理。** 单次最长 5 分钟，达到上限后仍需确认发送。录音时按 `Esc` 可以丢弃。遇到服务错误，按浮窗提示重试或检查设置。
3. **核对后再创建。** 转写结果会填回原来的任务编辑器。一周重复多次时，检查勾选的星期和近期日期预览。清单重名或无法唯一匹配时，保留当前选择并提示核对。只有点「创建任务」才会保存。

录音结束后，应用会尽量裁去首尾明显的静音，保留句中停顿。部分包含明确日期、时间和单个动作的短句，转写后可在本地直接填入草稿。其余内容交给配置的模型解析，包括重复、提醒、优先级和口头更正。相对日期以停止录音时的本地时间为准，跨午夜返回结果或重试时也沿用这个时间。

### 配置语音与 AI

在「设置 → 语音与 AI」分别选择语音转写与任务解析服务。可以使用同一个兼容服务，也可以使用两个不同的服务商。

| 阶段 | 可选接口 | 本次处理会发送什么 |
| --- | --- | --- |
| 语音转写 | OpenAI 兼容的音频转写接口、Google Gemini | 录音 |
| 任务解析（按需） | OpenAI Chat Completions 或兼容接口、OpenAI Responses、Claude Messages、DeepSeek、Google Gemini | 转写文本、本地时间、日期参考和任务填写规则 |

| Windows 设置 | Mac 设置 |
| --- | --- |
| <img src="docs/screenshots/voice-api.png" width="410" alt="Windows 版的转写服务、解析服务和获取模型按钮"> | <img src="docs/screenshots/mac-api.png" width="365" alt="Mac 版的服务地址、模型选择与手动输入栏"> |

- 选择格式后填写基础地址或完整接口地址，密钥单独填入 API Key 栏。两步的接口兼容时可以共用地址和密钥。用 Claude 或 DeepSeek 解析时，另选一个转写服务。
- 从预设中选择、点「获取模型」查询服务商，或直接输入服务商提供的模型 ID。请确认账号有权调用，且模型支持所选操作。保存配置后回到任务编辑器。
- 语音为可选联网功能，服务商可能收费并保留请求。密钥在 Windows 使用当前用户的加密存储，在 Mac 存入钥匙串，可随时清除。密钥与模型配置不随任务备份迁移。

## 日历与课表

**同一天的三种看法。** 下图采用示例数据。12 月 18 日上午有电路实验，下午要提交报告，还要留出时间在 18:00 前完成整个项目。切换月、周、日时可围绕选中日期继续查看。

![同一周的课程、任务、全天安排和截止时间。红线标出当前时间。](docs/screenshots/week.png)

| 月视图 · 查看分布 | 日视图 · 安排每个时段 |
| --- | --- |
| <img src="docs/screenshots/calendar.png" width="450" alt="月视图填满工作区，右栏展示当天日程与清单截止时间"> | <img src="docs/screenshots/day.png" width="450" alt="日视图按时长展示课程与定时任务"> |

- **月**　表格随窗口宽高伸缩。点击日期查看当天的详情，点击月份标题直接跳转。连续翻月会记住日号，从 1 月 31 日经过二月再到三月时会回到 31 日。
- **周**　每列一天。课程块按时长绘制，重叠课程并排显示。全天日程和只设日期的待办放在顶部。横向滚动时，小时刻度保留在左侧。
- **日**　把选中日期的安排展开为单列。红线标记当前时间，点「今天」回到当前时段。在周、日视图双击空白时段可直接新建任务，预填整点或半点。
- **从课表创建待办**　打开一节课，点「创建待办」。编辑器会带入课程名、开始时间和地点。改成「预习电路实验」，把截止时间提前即可。全天日程只带入日期，新任务独立保存，原有课表保持不变。

<details>
<summary>查看 Mac 版的月、周、日视图</summary>

![Mac 月历与所选日期的日程](docs/screenshots/mac-month.png)
![Mac 周课表，课程和截止时间同屏](docs/screenshots/mac-week.png)
![Mac 日视图和当前时间线](docs/screenshots/mac-day.png)

</details>

### 导入与订阅

| 手上的文件或链接 | 操作和更新方式 |
| --- | --- |
| 学校导出的 ZIP | 在「日历 → 导入课表」直接选 ZIP。包内各级文件夹的 `.ics` 和 `.ICS` 会合并成一份来源。拿到更新版本后可重新导入同名文件。 |
| 单个 `.ics` | 直接导入 [iCalendar](https://datatracker.ietf.org/doc/rfc5545/) 事件。在本地离线查看，日期和时刻按事件时区处理，全天课程保留原日期。 |
| HTTPS 或 `webcal://` 订阅 | 在「日程来源」粘贴直接返回日历数据的链接，例如 Canvas 的 Calendar Feed。可手动刷新或移除。打开日历时会检查距上次更新至少 6 小时的订阅，断网时仍可查看上次成功获取的内容。 |

| 管理课表文件与订阅 | 从一节课创建待办 |
| --- | --- |
| <img src="docs/screenshots/sources.png" width="390" alt="日程来源包含导入课表、添加订阅和移除按钮"> | <img src="docs/screenshots/event-task.png" width="400" alt="电路实验详情与创建待办入口"> |

**立即试用**　[下载示例课表](https://raw.githubusercontent.com/JerryPhoenixCKY/CKYTODO/main/docs/examples/spring-timetable.ics)，导入后跳到 **2027 年 2 月 22 日**所在周。课表包含周一课程、隔周三的实验和周五的全天提醒。第二周的课调到 3 月 2 日，3 月 8 日停课。示例时间以中国标准时间为准。

<details>
<summary>支持的课表规则、导入限制与常见问题</summary>

- 支持按日、周、月、年重复，限定次数、结束日期、单次加课、调课与停课。暂不支持小时级重复、一次修改所有后续课程或无法识别的时区。
- 每个来源最多 2 MiB，最多 32 个来源。ZIP 最多 16 MiB、128 个日历文件，解压后的日历内容合计上限 2 MiB。文件损坏时保留原有课表。
- 若拿到的是图片、Excel 或要求登录的网页，请先在原平台导出 ICS 或获取订阅地址。导入的日程只读，课程变动及课程提醒由原平台管理。
- [Google 日历导出说明](https://support.google.com/calendar/answer/37111) · [Canvas 日历订阅说明](https://community.instructure.com/en/instructure/kb/articles/662804-how-do-i-view-the-calendar-ical-feed-to-subscribe-to-an-external-calendar)

</details>

## 重复与提醒

选中日期后，可以使用快捷时间、时钟或直接填写到分钟。选择「全天」只保留日期。重复规则以首次截止日期为第 1 次，保存前就能看到接下来的日期。

| 例子 | 设置方式 |
| --- | --- |
| 每隔 3 天复习 | 选「每天」，间隔设为 3 天。 |
| 隔周一、四提交进展 | 选「每周」，间隔为 2，勾选周一和周四。选「指定次数」并填 8，第一次也计入总数。 |
| 每月最后一个星期五结算 | 选「每月」，切换到按星期，选择最后一个星期五。也可以固定在某一天。 |
| 每年续费 | 选「每年」，月份取自首次截止日期。可以一直重复、限定结束日期，或指定总次数。 |

<p align="center"><img src="docs/screenshots/task-schedule.png" width="490" alt="隔周一和周四下午两点半汇报，共八次，提前十五分钟提醒"></p>

勾选完成后保留历史记录，并生成下一次任务。逾期后才完成时，已错过的日期计入总次数，下一次从仍在未来的日期开始。

**提醒**可以在截止时触发，也可以提前 5、10、15、30 分钟、1 小时或 1 天。全天任务以「设置 → 任务与提醒」指定的时刻为基准。关闭主窗口后可继续在后台提醒，完全退出应用会停止提醒。

## 桌面小组件

卡片停留在普通应用窗口下方。Windows 可以按 `Win + D` 回到桌面，Mac 可以从菜单栏图标显示或收起卡片。点击任务标题进入编辑，直接勾选即可完成，右上角的加号用于添加今天的任务。

| Windows · 香芋紫 | Mac · 暮云蓝 |
| --- | --- |
| <img src="docs/screenshots/widget-lilac.png" width="326" alt="Windows 桌面卡片，列出任务和清单截止时间"> | <img src="docs/screenshots/mac-widget.png" width="326" alt="Mac 暮云蓝小组件，日期栏和点阵月历"> |

- **跳到某一天**　点击大号日期打开今天，点击点阵月历里的格子跳到对应日期。绿色标出符合当前筛选条件的截止日。
- **自由排序**　长按标题约 0.35 秒，上下拖到插入线再松开。靠近边缘会自动滚动，移到列表外松开可取消。主窗口的排序保持不变。要还原，在「桌面与启动」选择「恢复按截止时间排序」。
- **调节尺寸**　拖动顶部移动，拖动右下角缩放。宽和高可以分别固定或自动调整，小组件字号也可以单独设置。窄窗口中 `!` 代表重要、`!!` 代表紧急，悬停可看完整内容。
- **控制显示范围**　展示 1–10 项，按全部、今天、未来七天筛选，也可只看重要和紧急任务或隐藏清单截止日期。应用优先选出符合条件且截止最早的事项，再应用你保存的相对顺序。[查看小组件设置](docs/screenshots/widget-settings.png)

## 界面与设置

在 Windows 和 Mac 上，打开**设置 → 个性化 → 主题色**，即可在六套配色间切换。主窗口、日历、编辑器、弹窗和桌面小组件会一起更新。清单保留各自的颜色，换个主题也能认出同一组任务。

### v1.24.1 · 街机黄与墨白

**街机黄**用金黄突出当前选项，鼠标悬停时按钮变为亮橙色。暖黄侧栏上，青绿标题划分工作空间和清单，杏橙色数字标出各组的任务数量。

![街机黄主题的今日待办。金黄色进度卡显示已完成四项中的一项，右侧日历用绿色标出有任务截止的日期。](docs/screenshots/theme-arcade.png)

**墨白**以黑白灰为底，用薄荷绿点亮进度条、线圈本上的勾号和日历中的截止日。紧急任务带有珊瑚红标签，方便从长清单里找到。

![墨白主题下的同一组任务。选中项为黑底白字，实验报告标为紧急，清单名称旁保留原色方块。](docs/screenshots/theme-mono.png)

| 街机黄 · 桌面小组件 | 墨白 · 桌面小组件 |
| --- | --- |
| <img src="docs/screenshots/widget-arcade.png" width="326" alt="街机黄小组件，金黄日期栏下方显示青绿计数和杏橙色重要标签"> | <img src="docs/screenshots/widget-mono.png" width="326" alt="墨白小组件，点阵日历显示薄荷绿截止日，红色标签突出紧急任务"> |

### 其他四套主题

默认的香芋紫以 `#A882FF` 搭配浅紫侧栏与暖白工作区。暮云蓝在进度卡与日期栏加入像素云层和星点。点击下方小组件可查看对应的主界面。

| 香芋紫 | 海洋蓝 | 爱马仕橙 | 暮云蓝 |
| --- | --- | --- | --- |
| [<img src="docs/screenshots/widget-lilac.png" width="192" alt="香芋紫小组件">](docs/screenshots/today.png) | [<img src="docs/screenshots/widget-blue.png" width="192" alt="海洋蓝小组件">](docs/screenshots/theme-blue.png) | [<img src="docs/screenshots/widget-orange.png" width="192" alt="爱马仕橙小组件">](docs/screenshots/theme-orange.png) | [<img src="docs/screenshots/widget-dusk.png" width="192" alt="暮云蓝小组件">](docs/screenshots/mac-today.png) |

### 动效与布局

方正按钮配有实心描边和硬阴影。悬停时按钮抬起，按下时阴影缩短，点击区域保持稳定。开启「减少动态效果」后，按钮仍会用颜色回应操作。[视觉参考](https://www.loot-drop.io/)

![日历工具栏按钮的悬停和按压反馈](docs/screenshots/buttons.gif)

**拖动布局**　「工作空间」和「我的清单」各自支持上下拖动排序。左右侧栏可以独立调宽，拖动分隔线后自动保存。`Esc` 取消、双击恢复自动宽度。用 `Tab` 选中分隔线后也可以用方向键调整，`Home` 还原。窗口变窄时侧栏自动收拢，放大后恢复。

| 设置页 | 可以调整的内容 |
| --- | --- |
| 工作区 | 三种语言、字号 85%–150%、启动页、排序、紧凑行、月周日视图、每周第一天和日历可见项 |
| 任务与提醒 | 新任务的默认清单、重要程度、截止日期、提醒时间、全天提醒基准及总开关 |
| 桌面与启动 | 小组件开关、宽高、数量、筛选、排序重置、开机登录后启动 |
| 数据与字体 | 按语言选择、导入和预览字体，导出完整备份或离线副本、恢复备份、打开数据目录 |
| 个性化 | 六种主题、动画、今日进度、右栏与 3 / 5 / 8 / 10 项预览、侧栏计数、清单与标签、周末底色、小组件字号及可见内容。可单独重置本页。 |
| 语音与 AI | 转写与解析接口、基础地址、密钥、获取模型、自定义模型和清除配置 |
| 回收站 | 查看任务剩余保留时间，逐项或全部还原，彻底删除或清空 |

| 工作区和语言 | 主题与显示选项 |
| --- | --- |
| <img src="docs/screenshots/settings.png" width="390" alt="工作区的语言切换、字号与日历偏好"> | <img src="docs/screenshots/personalize.png" width="390" alt="六个主题和个性化选项"> |

[繁體中文主視窗](docs/screenshots/today-hant.png) · [English workspace](docs/screenshots/today-en.png)

### 快捷键

| 操作 | Windows | Mac |
| --- | --- | --- |
| 新建任务 / 清单 | `Ctrl + N` / `Ctrl + Shift + N` | `⌘ N` / `⌘ ⇧ N` |
| 搜索 | `Ctrl + F` | `⌘ F` |
| 在任务列表撤销勾选 | `Ctrl + Z` | `⌘ Z` |
| 批量选择时选中所有已完成任务 | `Ctrl + A` | `⌘ A` |
| 保存编辑 | `Ctrl + Enter` | `⌘ Return` |
| 关闭当前弹窗或取消拖动 | `Esc` | `Esc` |

## 备份与迁移

在原电脑的「设置 → 数据与字体」导出备份，将文件复制到新电脑，再用同一页面的「恢复备份」导入。Windows 和 Mac 支持双向迁移。恢复会替换当前数据，建议先备份目标电脑。两台电脑上的后续更改需要手动迁移。

- **导出备份**会保留任务、清单、子步骤、重复和提醒、日程、可刷新的订阅地址及共用偏好。
- **导出离线副本**会去除 CKYTODO 保存的订阅地址，仍包含任务、备注和日程原文。分享前请检查内容中的私人信息或会议链接。
- 新电脑需要重新配置语音服务与系统权限。Mac 本地数据目录为 `~/Library/Application Support/CKYTODO`。

<p align="center"><img src="docs/screenshots/backup.png" width="590" alt="导出备份、离线副本与恢复入口"></p>

## 开发历程

早期开发围绕两个使用场景展开。做计划时，要在同一张月历上看到任务和清单各自的截止时间。做其他事情时，要能随时回到桌面查看待办。可以安装的主程序和桌面卡片成形后，后续版本陆续解决了字体太小、小组件尺寸不合适、侧栏顺序固定，以及大任务量下操作变慢的问题。

<details>
<summary>展开版本时间线和早期性能实测</summary>

时间线按原始构建日期排列。标为 **Windows 归档** 的版本保留了原始 EXE，MSI 使用同一安装模板重新封装。这些版本缺少可核对的完整源码和 Mac 安装包，GitHub 生成的源码压缩包仅含更新说明与校验值。旧版可能丢失新版数据，请优先使用[最新版](https://github.com/JerryPhoenixCKY/CKYTODO/releases/latest)。

| 日期 | 公开版本 | 这一版解决了什么 |
| --- | --- | --- |
| 2026-12-02 | [v1.3.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.3.0) | 发布 Windows 安装包、单文件程序和两个桌面快捷方式。四页设置把任务默认值、提醒、小组件筛选、字体和备份集中到应用内，支持从 1.2.0 原位升级。 |
| 2026-12-02 | [v1.3.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.3.1) | 加入五档字号。选一次即可同步到主窗口、编辑器和小组件，偏好随备份保存。 |
| 2026-12-02 | [v1.4.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.4.0) | 小组件支持拖角缩放，也能只固定宽度或高度。改变卡片尺寸时，用户选择的字号保持稳定。 |
| 2026-12-04 | [v1.5.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.5.0) | 侧栏支持组内拖动、边缘滚动和跨页排序。优化新建任务时的焦点和后台刷新，并用真实键盘验证微软拼音选词、退格、换行和保存。 |
| 2026-12-04 | [v1.6.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.6.0) | 修复高分屏和不同缩放显示器之间的绘制问题，改善 150% 字号下的窄窗布局。切换视图和翻月时复用任务与日期索引，桌面卡片在内容相同时保留已有控件。 |
| 2026-12-11 | [v1.6.0 Mac 版](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.6.0-mac.1) | 为 Apple 芯片和 Intel Mac 提供同一份安装镜像。加入与 Windows 互通的备份、菜单栏快捷操作、桌面层卡片、系统通知，以及跟随 macOS 的深色外观。 |
| 2026-12-11 | [v1.7.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.7.0) | Windows 和 Mac 同步加入课表文件导入、日历订阅、月／周／日视图。日程来源和视图选择随备份迁移。 |
| 2026-12-11 | [v1.8.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.8.0) | 重排今日待办，统一主窗口、编辑器、设置和小组件的视觉样式。日历新增直接导入课表和跳转到指定日期的入口。 |
| 2026-12-11 | [v1.8.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.8.1) | Windows 和 Mac 可直接导入包含多份 ICS 的 ZIP 课表，保留各日历的时区、重复安排及同一时段的不同课程。 |
| 2026-12-11 | [v1.9.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.9.0) | 月历随窗口伸缩。周和日视图改为时间表，可同时查看课程时长、重叠安排、任务和清单截止时间。 |
| 2026-12-11 | [v1.9.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.9.1) | 在 Windows 和 Mac 的「今日待办」中恢复插画进度卡，以及大号完成数和百分比。 |
| 2026-12-11 | [v1.9.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.9.2) | 任务和清单共用编辑器风格的删除确认框，显示对象名称和删除后果，取消后可继续编辑原草稿。 |
| 2026-12-12 | [v1.10.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.10.0) | 在日历时段直接创建任务，选择全天或具体时间，自定义重复间隔、星期和结束条件，并预览实际日期。 |
| 2026-12-12 | [v1.10.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.10.1) | 编辑器和设置采用方正的选项框，紫色选中项与键盘焦点更容易区分。月、周、日视图沿用相同的切换样式。 |
| 2026-12-12 | [v1.10.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.10.2) | 桌面小组件的边框、按钮与主界面统一。主紫色标出今天，任务和清单在打开后保留选中标记。 |
| 2026-12-12 | [v1.10.3](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.10.3) | 桌面小组件采用像素手账造型，加入双环日期牌、选中书签和硬边阴影。 |
| 2026-12-12 | [v1.10.4](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.10.4) | 小组件改用紫色海报式页眉，大号日期与点阵月历并排，待办区域用墨色分隔线与计数标签区分层次。 |
| 2026-12-12 | [v1.11.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.11.0) | 从桌面日期或点阵月历直达对应日期的日历，悬停可读出完整的待办信息。 |
| 2026-12-12 | [v1.11.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.11.1) | 课表导入成功后直接显示日历。日程详情集中显示标题、时间、地点和说明，文件和订阅可在「日程来源」中管理。 |
| 2026-12-12 | [v1.12.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.12.0) | Windows 和 Mac 主窗口采用紫色海报式布局，月、周、日视图用绿色提示截止日。桌面小组件放大了可点击的点阵月历。 |
| 2026-12-12 | [v1.12.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.12.1) | 新增去除订阅地址的离线备份，收紧课表导入、订阅下载和备份恢复检查，限制 Mac 小组件的系统操作权限。 |
| 2026-12-12 | [v1.12.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.12.2) | 小组件日期栏恢复左右排布，窄窗口和大字号下仍可点击右侧月历查看当天安排。 |
| 2026-12-12 | [v1.13.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.13.0) | 从单次课程或日程创建独立待办。周视图和日视图显示当前时间，点「今天」即可定位。 |
| 2026-12-15 | [v1.14.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.14.0) | 在设置中加入简体中文和英语切换，Windows 和 Mac 的主窗口、小组件、编辑器、日历、菜单和提醒同步更新。 |
| 2026-12-15 | [v1.14.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.14.1) | Windows 和 Mac 内置 Space Grotesk 和 Space Mono，主窗口和桌面小组件都能离线显示两款英文字体。 |
| 2026-12-15 | [v1.15.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.15.0) | 主窗口、编辑器和桌面小组件采用方形按钮与硬阴影。悬停时按钮抬起，按下后落下，支持系统的减少动态效果设置。 |
| 2026-12-15 | [v1.15.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.15.1) | 调亮紫色侧栏和进度卡，加粗英文正文、清单名和时间标签。在窄窗口里为英文导航和数量角标预留空间。 |
| 2026-12-15 | [v1.15.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.15.2) | 恢复原来的紫色色相，保留更明亮的侧栏、加粗的英文和按钮动效。 |
| 2026-12-15 | [v1.15.3](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.15.3) | 主窗口和小组件改用浅紫侧栏、暖白底色和深色描边。紫色标出今天和选中项，绿色标出有待办的日期。 |
| 2026-12-15 | [v1.16.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.16.0) · Windows 归档 | 在设置中单独控制主题、动画、今日进度卡、右侧预览、周末底色以及小组件的字号和显示内容。 |
| 2026-12-15 | [v1.16.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.16.1) · Windows 归档 | 清单编辑器换用与主题协调的色板，也可输入六位十六进制色号。 |
| 2026-12-15 | [v1.16.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.16.2) · Windows 归档 | 左右侧栏都能拖动调整宽度，分别记住设置。双击分隔线恢复自动宽度，也可用键盘调整。 |
| 2026-12-17 | [v1.16.3](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.16.3) · Windows 归档 | 移除侧栏边缘突出的点状把手。将指针放在分隔线上仍能直接拖动。 |
| 2026-12-17 | [v1.17.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.17.0) · Windows 归档 | 长按小组件中的任务并上下拖动即可排序。可以在设置里恢复按截止时间排列。 |
| 2026-12-17 | [v1.17.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.17.1) · Windows 归档 | 隐藏左侧栏的竖向滚动条，保留滚动操作。桌面小组件开关改为方形。 |
| 2026-12-17 | [v1.17.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.17.2) · Windows 归档 | 移除小组件开关的黑色外框，保留通过颜色和滑块位置识别开关状态的方式。 |
| 2026-12-17 | [v1.18.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.18.0) | 增加个性化设置、清单色板、可调宽度的双侧栏和小组件长按排序。新增组合搜索、子步骤进度、勾选撤销和编辑防误关。改进月末翻页、窄屏周视图和大字号小组件。Windows 恢复备份前会保留不同的历史副本。 |
| 2026-12-17 | [v1.19.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.19.0) · Windows 归档 | 首次支持将一段录音转写并解析为可编辑的任务草稿。可以在创建前核对时间、优先级和重复周期。 |
| 2026-12-18 | [v1.19.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.19.1) · Windows 归档 | 录音、说话示例和配置提示移到任务编辑器，语音服务的 API 与模型配置并入设置。 |
| 2026-12-18 | [v1.20.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.20.0) · Windows 归档 | 支持多种服务接口格式，可获取服务提供的模型列表，或直接填写自定义模型 ID。 |
| 2026-12-18 | [v1.20.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.20.1) · Windows 归档 | 主题颜色同步到主窗口、编辑器、日历和小组件。海洋蓝替代樱花粉。 |
| 2026-12-18 | [v1.20.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.20.2) · Windows 归档 | 加入爱马仕橙与暮云蓝。暮云蓝在进度卡和小组件日期栏加入像素天空。 |
| 2026-12-18 | [v1.21.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.21.0) | 新增繁體中文、普通话和英语语音草稿、自选转写与解析模型、四套全局主题。Mac 通用版通过 Apple 芯片及 Intel 原生测试，验证 Windows 与 Mac 的备份往返。 |
| 2026-12-18 | [v1.21.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.21.1) | 繁體中文在 Windows 优先使用微軟正黑體 UI，在 Mac 优先使用蘋方。切换语言后，主窗口、设置、编辑器及小组件的字体随之更新。 |
| 2026-12-18 | [v1.22.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.22.0) | 在「设置 → 数据与字体」选择系统字体或导入 TTF、OTF 文件。输入自己的文字预览，三种语言分别保存字体，主窗口和小组件即时更新。 |
| 2026-12-18 | [v1.23.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.23.0) | 在「已完成」中跨页多选或全选。单条和批量删除的任务都可以在「设置 → 回收站」中还原，满 30 天自动彻底删除。 |
| 2026-12-20 | [v1.24.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.24.1) | 在「设置 → 个性化 → 主题色」选择街机黄或墨白。主窗口、日历、编辑器和桌面小组件同步换色，清单保留各自的颜色。 |
| 2026-12-20 | [v1.24.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.24.2) | 录音浮窗精简为七个任务要素。部分时间明确的短句在转写后直接填入草稿，省去一次解析请求。 |
| 2026-12-20 | [v1.25.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.25.0) | Windows 和 Mac 新增本机账号。注册时选择像素头像，点击左侧栏底部的用户名即可切换。旧版任务保留在离线空间。 |
| 2026-12-20 | [v1.25.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.25.1) | Mac 从本版起仅面向 Apple Silicon（M 系列芯片），最低系统版本仍为 macOS 13。Windows 继续支持 Windows 10 和 11。 |
| 2026-12-28 | [v1.26.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.26.0) | 登录页换上了抱着清单的像素猫。Windows 和 Mac 现在都能从 24 个头像里挑选角色，已有账号和离线空间也能随时更换。 |

在 v1.6.0 发布前，同一台 Windows 电脑用 2 万条示例任务做了前后对比。18 次工作区切换的中位耗时从约 **88 毫秒降至 32 毫秒**，12 次相邻月份切换从约 **77 毫秒降至 25 毫秒**。双屏检查还验证了 326 DIP 宽的小组件在 100% 和 200% 缩放下分别绘制为 326 和 652 个物理像素。

</details>

## 数据与字体

Windows 的离线空间沿用 `%LOCALAPPDATA%\Dayfold`，本机账号各自保存在 `%LOCALAPPDATA%\CKYTODO\Accounts\local` 下的独立目录。在「设置 → 数据与字体」可以手动导出备份，换到另一台电脑后再导入。恢复前会在数据文件夹保留当前数据的 `.ckytodo` 副本。若原自动备份内容不同，还会保存一份带时间戳的 `.bak`。旧版 `.dayfold` 备份也可导入。

### 自定义界面字体

1. 在「设置 → 工作区」切到要调整的语言，打开「数据与字体」。选择电脑上已安装的字体，或点「导入字体」一次选取多个 TTF / OTF 文件，每个文件最大 64 MiB。Windows 还可以将文件拖入字体区域。
2. 在预览框输入常用的字、数字或任务标题，切换字体比较效果。点「应用字体」后，主界面和小组件立即更新。简体中文、繁體中文和 English 分别记住选择。
3. 点「恢复默认」可切回原来的字体。导入的字体仅存放在本机应用目录，不安装到系统，也不随任务备份导出。移除未使用的字体只会删除应用内副本。

默认情况下，繁體中文优先使用 Windows 的微軟正黑體 UI 或 Mac 的蘋方（PingFang TC）。简体中文优先使用本机可用的[乐米像素体](https://font.leminet.cn/)。英文使用随应用打包的 **Space Grotesk** 和 **Space Mono**。[字体来源与许可](third_party/fonts/manifest.json)

[Windows 构建](build/build.ps1) · [Windows 测试](tests/check.ps1) · [Mac 构建](mac/build.sh) · [Mac 打包](mac/package.sh) · [跨平台验证和发布](.github/workflows/macos.yml)

推送到 `main` 的应用改动通过双平台验证后会自动发布。未指定更高版本时，补丁号自动加一。两份 README 的下载链接、更新摘要和时间线随发布同步更新。可按[双语发布说明示例](docs/releases/1.24.1.json)添加功能介绍和截图。单独修改文档不会触发发版。
