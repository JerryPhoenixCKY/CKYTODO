# CKYTODO

[简体中文](README.md) · **English**

CKYTODO is an offline desktop to-do app for Windows and Mac. **A list can have a deadline of its own, and so can each task in it.** Both appear on the same calendar. Open the main window to plan your week or return to the desktop to see what is due on the widget.

**[Download for Windows](https://github.com/JerryPhoenixCKY/CKYTODO/releases/latest/download/CKYTODO-Setup.msi)** · **[Download the universal Mac disk image](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.6.0-mac.1/CKYTODO-macOS-universal.dmg)** · [All releases and SHA-256 checksums](https://github.com/JerryPhoenixCKY/CKYTODO/releases)

![The monthly calendar with December 16 selected. The agenda shows a list due at 17:00 and two tasks due at 18:00 and 20:00.](docs/screenshots/calendar.png)

## Getting started

### macOS

Requires **macOS 13 Ventura or later**. The same DMG runs on Apple silicon and Intel Macs. Open it, drag CKYTODO to Applications, eject the disk image, and launch the app from Applications. The public build is ad-hoc signed and has not been notarized by Apple. If macOS flags the developer as unidentified, check the SHA-256 on the release page and follow Apple’s instructions for opening an individual app. [Apple’s guide](https://support.apple.com/en-us/102445)

Use the CKYTODO menu bar icon to open the main window or show the desktop card. The card sits beneath ordinary windows. Drag it to move or resize it, or check off a task directly. Use `⌘ N` for a new task, `⌘ ⇧ N` for a new list, `⌘ F` to search, `⌘ ,` for Settings, and `⌘ Return` to save. Closing the main window keeps reminders running. Use `⌘ Q` to quit. Notifications and launch at login follow the permissions set on your Mac.

**To move between Windows and Mac**, export a backup under **设置 → 数据与字体** (Settings → Data and Fonts) on the original computer and restore it on the other. This manual transfer carries lists, tasks, steps, deadlines, recurrence, reminders, and shared preferences. The Mac stores data in `~/Library/Application Support/CKYTODO`. Each Mac manages its own login permissions. Restored widget positions are fitted to the available display area.

### Windows

The Windows edition runs on Windows 10 and 11 with .NET Framework 4.8 or later. Windows 10 version 22H2 and Windows 11 already include a compatible runtime. The app interface is in Simplified Chinese. This guide includes the on-screen labels for key controls. [Microsoft’s Windows and .NET Framework version guide](https://learn.microsoft.com/dotnet/framework/install/versions-and-dependencies)

1. Download and run `CKYTODO-Setup.msi`. It creates two desktop shortcuts, **CKYTODO** for the main window and **CKYTODO 小组件** for the widget. The MSI is the only file you need to share with someone else.
2. Open **CKYTODO**. Click the plus sign beside **我的清单** (My Lists) to create a list, or press `Ctrl + N` to add your first task to the inbox. Give it a due date to see it on the calendar.
3. Double-click **CKYTODO 小组件** to show the widget on the current display. Closing the main window leaves reminders and the enabled widget running. To quit the app, right-click its icon in the Windows notification area and choose **退出 CKYTODO** (Exit CKYTODO).

## Features

### Organize tasks into lists

Each task belongs to one list. Give lists a name and color, then add notes, tags, and individually checkable steps to each task. Choose **Normal**, **Important**, or **Urgent** as its priority. The **重要任务** (Important Tasks) view brings together unfinished tasks marked Important or Urgent. Deleting a custom list moves its tasks back to the inbox.

**今日待办** (Today) groups overdue items, items due today, and completed tasks that were due today. **未来七天** (Next Seven Days) helps you plan ahead. Press `Ctrl + F` to search task titles, notes, tags, and list names. Sort a task view by deadline, priority, or creation time.

### See list and task deadlines on one calendar

In the screenshot above, the **读书计划** (Reading Plan) list is due at **17:00 on December 16**. One of its tasks, **整理读书笔记** (Organize Reading Notes), has its own deadline at **20:00**. Select December 16 to see both in the day’s agenda, alongside **方案评审** (Proposal Review) from the Work list at **18:00**. Each entry tells you whether a task or an entire list is due.

Set just a date or add an exact time. A task created from the calendar starts with the selected date. A task created inside a list starts in that list. In Settings, choose whether to show completed tasks and list deadlines independently, and whether the week starts on Monday or Sunday.

### Recurring tasks and reminders

Tasks with due dates can repeat daily, weekly, or monthly. Completing a recurring task keeps a record of that occurrence and creates the next one. Set a reminder for the deadline itself, or for 5, 10, 15, or 30 minutes, one hour, or one day beforehand. For date-only tasks, choose the hour that reminders count back from. Leave the app running in the notification area to receive reminders while the main window is closed.

### Desktop widget

The widget sits on the desktop beneath ordinary app windows. Show the desktop to see today’s date, a mini calendar marking days with deadlines, and the task list. Check off a task on the card, click its title to edit it, or use the plus sign in the upper-right corner to create a task for today.

<img src="docs/screenshots/widget.png" alt="The widget shows today’s date, a mini calendar, and four agenda entries, including a list deadline and an urgent task." width="326">

Drag the header to move the widget or its lower-right corner to resize it. Width, height, and text size are independent. For example, you can fix the width and let the height follow the contents. Show 1–10 items across all dates, today, or the next seven days. You can also filter for Important and Urgent tasks or hide list deadlines.

## Interface design

A dark purple sidebar frames a pale workspace. The **`#A882FF`** accent marks the New Task button and the selected calendar date. Lime highlights today, while berry-colored text and explicit labels identify overdue or urgent items. Each list’s color carries from the month grid into the daily agenda. A check mark on a calendar forms the app icon. Dark outlines and hard-edged shadows on the cards and buttons complement the Lemi pixel typeface.

| When you use the app | How the layout adapts |
| --- | --- |
| Planning in a wide window | Switch views and lists on the left. The center shows tasks or the month calendar. The right panel previews upcoming deadlines in task views and the selected day’s agenda in calendar view. |
| Using a small window or large text | A navigation button opens the collapsed sidebar. Long task titles wrap, and you can scroll to the day’s agenda. In a narrow Settings window, controls move below their labels. |
| Moving between displays with different scaling | The main window, editors, and widget redraw at the destination display’s pixel density. The app’s text size is adjustable separately, including date pickers and drop-down menus. |

Drag rows up or down within **工作空间** (Workspace) or **我的清单** (My Lists). Release at the insertion line to place a row. Each group remembers its order. To move through a long list, drag toward the edge to scroll or hover over a paging button to change pages. Press `Esc` to cancel the drag.

| Windows shortcut | Action |
| --- | --- |
| `Ctrl + N` / `Ctrl + Shift + N` | Create a task / create a list |
| `Ctrl + F` | Focus the search box |
| `Ctrl + Enter` | Save in the task editor |
| `Win + D` | Show the Windows desktop and widget |

The title field takes focus when you create a task. With a Chinese input method, Space or Enter confirms a candidate. Enter adds a line in notes or advances to the next checklist step when editing steps.

## Settings

| Settings page | What you can change |
| --- | --- |
| 工作区 · Workspace | App text size (85%, 100%, 115%, 130%, or 150%), startup view, default sort order, compact task rows, first day of the week, and calendar contents |
| 任务与提醒 · Tasks and Reminders | Default list, priority, due date, and reminder for new tasks, plus the reminders switch and the reference hour for date-only tasks |
| 桌面与启动 · Desktop and Startup | Widget visibility, fixed or automatic width and height, item count, date range, priority filter, list deadlines, and launch at sign-in |
| 数据与字体 · Data and Fonts | Export or restore a backup, open the local data folder, or import the Lemi pixel font |

Text size defaults to 100% and applies to the main window, editors, Settings, and widget. Widget dimensions use Windows device-independent pixels (DIPs). In **桌面与启动** (Desktop and Startup), choose **恢复自动大小** (Restore Automatic Size) to let the card fit its contents again.

<img src="docs/screenshots/settings.png" alt="Workspace settings in CKYTODO 1.6.0, including text size, startup view, task sorting, and calendar options." width="560">

## Development history

Early development focused on two everyday needs. The calendar needed to show each project’s deadline alongside its tasks, and the desktop needed to show what was due at a glance. Once the Windows installer and desktop card were in place, subsequent releases addressed text size, widget dimensions, sidebar ordering, and slow navigation in large task collections.

| Date | Release | What changed |
| --- | --- | --- |
| Dec 2, 2026 | [v1.3.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.3.0) | Shipped a Windows installer, a standalone executable, and two desktop shortcuts. Four settings pages brought together task defaults, reminders, widget filters, fonts, and backups. Users could upgrade in place from 1.2.0. |
| Dec 2, 2026 | [v1.3.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.3.1) | Added five text sizes across the workspace, editors, and widget. Backups include the selected size. |
| Dec 2, 2026 | [v1.4.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.4.0) | Added corner-drag resizing and independent width and height controls for the widget. Resizing the card preserves its text size. |
| Dec 4, 2026 | [v1.5.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.5.0) | Added sidebar reordering, edge scrolling, and dragging across pages. Improved focus and background refresh during task entry. Native keyboard tests covered Microsoft Pinyin candidate selection, Backspace, line breaks, and saving. |
| Dec 4, 2026 | [v1.6.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.6.0) | Fixed rendering on high-DPI displays and when moving between screens with different scaling. Improved narrow layouts at 150% text size. Switching views and calendar months reuses task and date indexes, and the widget keeps its existing controls when its contents stay the same. |
| Dec 11, 2026 | [v1.6.0 for Mac](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.6.0-mac.1) | Released one disk image for Apple silicon and Intel Macs. Added Windows-compatible backups, menu bar commands, a desktop-level widget, system notifications, and support for the macOS dark appearance. |

Before v1.6.0 shipped, a comparison on the same Windows PC used 20,000 sample tasks. Median latency fell from about **88 ms to 32 ms** across 18 workspace switches, and from **77 ms to 25 ms** across 12 switches between adjacent months. A dual-monitor check also confirmed that a 326-DIP widget rendered at 326 physical pixels wide at 100% scaling and 652 pixels at 200%.

## Local data and fonts

On Windows the data file and automatic backup live in `%LOCALAPPDATA%\Dayfold`. The folder retains its original name so earlier installations can upgrade in place. In **设置 → 数据与字体** (Settings → Data and Fonts), export a backup to move your data to another computer. Restoring saves a copy of the current data first. Older `.dayfold` backups can also be imported.

CKYTODO uses the Lemi pixel typeface (乐米像素体) when available and falls back to Windows fonts for missing fonts or glyphs. The installer includes the app and its icons. If you have a copy of the Lemi TTF file, import it in **数据与字体** (Data and Fonts), then quit and reopen the app. The typeface is provided by 杭州乐米网络科技有限公司. [Lemi Fonts](https://font.leminet.cn/)

## Build and test from source

The Mac app uses Swift, AppKit, and the system WebKit. On a Mac with the Xcode command line tools, run the following commands to produce the universal app and disk image in `release/mac/`.

```bash
bash mac/build.sh
swift mac/tests/model-check.swift
bash mac/package.sh
```

The Windows app uses C#, WPF, and .NET Framework 4.8. Windows Explorer hosts the desktop widget, and WiX Toolset 3.14 builds the MSI. On a Windows machine with .NET Framework 4.8, run these commands in PowerShell from the repository root.

```powershell
.\build\build.ps1
.\tests\check.ps1
```

The executable is written to `release\CKYTODO.exe`. Regression tests cover tasks, recurrence and reminders, backup recovery, calendar views, cross-monitor DPI, the widget, sidebar dragging, and keyboard input. Desktop tests need a signed-in interactive Windows session with Explorer running. The typing test briefly opens an isolated task editor and exercises native keyboard input, including candidate confirmation when Microsoft Pinyin is available. [Browse the tests](tests/)

To build the installer, add the WiX Toolset 3.14 `bin` directory to your PATH and run the following command from the repository root. It produces `release\CKYTODO-Setup.msi`.

```powershell
.\build\build.ps1 -Package
```
