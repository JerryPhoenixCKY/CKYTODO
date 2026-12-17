# CKYTODO

[简体中文](README.md) · **English**

CKYTODO is an offline desktop planner for Windows and Mac. See classes, meetings, task deadlines and whole-list deadlines together in month, week or day view. The desktop widget keeps upcoming to-dos visible when you return to the desktop.

**[Download the Windows installer (MSI)](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.18.0/CKYTODO-Setup.msi)** · **[Download the universal Mac disk image (DMG)](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.18.0/CKYTODO-macOS-universal.dmg)**

[v1.18.0 release notes](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.18.0) · [SHA-256 checksums](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.18.0/SHA256SUMS.txt) · [All releases](https://github.com/JerryPhoenixCKY/CKYTODO/releases)

**v1.18.0** adds search across fields and an eight-second window to undo a checkmark. Task and list editors ask before discarding changes. The calendar remembers your chosen day across short months and brings the selected date into view in a narrow week layout.

![The English calendar and daily agenda show classes, tasks and deadlines together.](docs/screenshots/calendar-en.png)

[View the Mac calendar in dark appearance](docs/screenshots/calendar-dark.png)

## Getting started

**Switch to English** on Windows or Mac. Open **设置** (Settings), stay on the first tab **工作区** (Workspace), and choose **English** at the top. The window and widget update immediately. [See the language switch](docs/screenshots/settings.png)

To verify your download, open a terminal in the download folder. Run `Get-FileHash -LiteralPath .\CKYTODO-Setup.msi -Algorithm SHA256` in Windows PowerShell or `shasum -a 256 CKYTODO-macOS-universal.dmg` on Mac. Compare the result with the entry for your file in the checksum list above.

### macOS

Requires **macOS 13 Ventura or later**. The same DMG runs on Apple silicon and Intel Macs. Open it, drag CKYTODO to Applications, eject the disk image, and launch the app from Applications. The public build is ad-hoc signed and has not been notarized by Apple. If macOS flags the developer as unidentified, check the SHA-256 on the release page and follow Apple’s instructions for opening an individual app. [Apple’s guide](https://support.apple.com/en-us/102445)

Use the CKYTODO menu bar icon to open the main window or show the desktop card. The card sits beneath ordinary windows. Drag it to move or resize it, or check off a task directly. Use `⌘ N` for a new task, `⌘ ⇧ N` for a new list, `⌘ F` to search, `⌘ ,` for Settings, and `⌘ Return` to save. Closing the main window keeps reminders running. Use `⌘ Q` to quit. Notifications and launch at login follow the permissions set on your Mac.

**To move between Windows and Mac**, export a backup under **设置 → 数据与字体** (Settings → Data & Font) on the original computer and restore it on the other. This manual transfer carries lists, tasks, steps, deadlines, recurrence, reminders, and shared preferences. The Mac stores data in `~/Library/Application Support/CKYTODO`. Each Mac manages its own login permissions. Restored widget positions are fitted to the available display area.

### Windows

The Windows edition runs on Windows 10 and 11 with .NET Framework 4.8 or later. Windows 10 version 22H2 and Windows 11 already include a compatible runtime. [Microsoft’s Windows and .NET Framework version guide](https://learn.microsoft.com/dotnet/framework/install/versions-and-dependencies)

1. Download and run `CKYTODO-Setup.msi`. It creates two desktop shortcuts, **CKYTODO** for the main window and **CKYTODO 小组件** for the widget. The MSI is the only file you need to share with someone else.
2. Open **CKYTODO**. Click the plus sign beside **我的清单** (My Lists) to create a list, or press `Ctrl + N` to add your first task to the inbox. Give it a due date to see it on the calendar.
3. Double-click **CKYTODO 小组件** to show the widget on the current display. Closing the main window leaves reminders and the enabled widget running. To quit the app, right-click its icon in the Windows notification area and choose **退出 CKYTODO** (Exit CKYTODO).

## Features

### Organize tasks into lists

Each task belongs to one list. Give lists a name and color, then add notes, tags, and individually checkable steps to each task. Choose **Normal**, **Important**, or **Urgent** as its priority. The **重要任务** (Important Tasks) view brings together unfinished tasks marked Important or Urgent.

New lists start with the current accent. Choose from [ten presets](docs/screenshots/list-colors-en.png), enter a six-digit hex code on Windows, or use the system color picker on Mac. Select **Revert** before saving to restore the original color. Changing the theme leaves saved list colors intact.

Choose **删除任务** (Delete Task) or **删除清单** (Delete List) in the editor to review the item’s name and what will happen. Deleting a task also removes its steps. Deleting a custom list moves its tasks back to the inbox. Press Esc or choose **取消** (Cancel) to return to your draft. [See the confirmation dialog](docs/screenshots/delete-confirmation.png)

**今日待办** (Today) groups overdue items, items due today, and completed tasks that were due today. **未来七天** (Next Seven Days) helps you plan ahead. Sort by deadline, priority, or creation time. Tasks with steps show how many you have completed.

**Search across fields** with `Ctrl + F` on Windows or `⌘ F` on Mac. Separate keywords with spaces. Each word can match a different field, including the title, list name, tags, notes, and steps. For example, searching for `Study calibration` can find a task on the Study list with a step called “Check calibration.” [See the matching excerpts](docs/screenshots/search-en.png)

**Undo a checkmark** within eight seconds of completing or reopening a task in the main task list. Click **Undo** beside **New Task**. This also removes any repeat created by that action and restores the widget order. Switching views, changing the search, or saving another change dismisses Undo.

**Keep an unfinished edit** by choosing **Keep editing**, the default when you press Esc, click Cancel, or close the editor after changing a task or list. Reverting your edits lets you close the editor directly.

### Import a timetable or subscribe to a calendar

Open **日历** (Calendar), click **导入课表** (Import Timetable), and select the ZIP from your school or an individual `.ics` file. The adjacent **日程来源** (Calendar Sources) button lets you add or refresh a subscription. [iCalendar specification](https://datatracker.ietf.org/doc/rfc5545/)

| What you have | How to use it |
| --- | --- |
| A ZIP timetable from a school or calendar app | Select the ZIP directly. CKYTODO imports the `.ics` and `.ICS` files inside it, including subfolders. The timetable appears as one local source. Reimport a ZIP with the same name to update it. |
| An individual `.ics` file | Select the file to keep an offline copy. If your provider also offers a feed URL, you can subscribe for updates. [Google Calendar export instructions](https://support.google.com/calendar/answer/37111?hl=en) |
| A calendar subscription link | Paste the provider’s iCal, ICS or webcal feed URL into Calendar Sources. In Canvas, open Calendar and select **Calendar Feed** to copy your personal URL. The address must return calendar data directly. [Canvas Calendar Feed instructions](https://community.instructure.com/en/instructure/kb/articles/662804-how-do-i-view-the-calendar-ical-feed-to-subscribe-to-an-external-calendar) |

In **Month**, date cells expand as you resize the window. Select a date to see its classes, tasks, and list deadlines. **Week** shows one column per day against a shared time axis. **Day** gives one date the full width. All-day classes and date-only deadlines appear at the top. Timed classes span their duration, overlapping classes sit side by side, and deadlines appear at the time they are due. Early classes and late deadlines automatically extend the visible hours.

![Week timetable with a Monday lecture and two deadlines, a Wednesday electronics lab and an all-day registration date on Friday.](docs/screenshots/week-timetable.png)

In Week and Day views, a thin rose line marks the current time in today’s column. Click **今天** (Today) to bring the current time into view. If you scroll to another hour, the marker keeps moving while you read.

Open a class in the calendar and click **创建待办** (Create Task). The draft keeps the class title, uses that occurrence’s start time as the deadline and puts the location in Notes. For a Wednesday lab at 14:00, you could rename the draft “Prepare for lab” and move the deadline to noon. All-day events give you a date-only deadline. Saving creates one independent task even when the class repeats.

[Current time in Week view](docs/screenshots/calendar-now.png) · [Create a task from event details](docs/screenshots/event-task.png) · [Mac Day view in dark mode](docs/screenshots/calendar-now-dark.png)

Timed events with a time zone follow the computer’s local time. All-day events keep their calendar dates. Subscriptions retain their most recent successful download for offline use. To keep subscriptions active on another computer, use **导出备份** (Export Backup) under Data & Font. To take only the downloaded timetable, choose **导出离线副本** (Export Offline Copy), which removes CKYTODO’s saved subscription addresses. Both files contain task notes and event text, which may include personal information and meeting links. Use version 1.7 or later on both computers when moving calendars between them.

Try the sample in the week of **February 22, 2027**. It includes a Monday lecture, a fortnightly Wednesday lab, and an all-day registration date on Friday. The next Monday lecture moves to **Tuesday, March 2**, and the **March 8** class is canceled. The sample timetable uses China Standard Time. [Download the sample timetable](https://raw.githubusercontent.com/JerryPhoenixCKY/CKYTODO/main/docs/examples/spring-timetable.ics)

While the calendar is open, CKYTODO checks subscriptions that were last updated at least **six hours** ago. Open Calendar Sources to refresh or remove a feed manually. Reimport a local file with the same name to update it. Each source can be up to **2 MiB**, with up to **32 sources**. For a spreadsheet, image or signed-in timetable page, first export iCalendar events from the original service. Imported events are read-only. Edit them in the original calendar, then refresh the subscription or reimport the file.

Supported schedules include daily, weekly, monthly and yearly series, occurrence counts or end dates, extra classes, and individual moves and cancellations. ZIP files can be up to 16 MiB, with up to 128 calendar files and 2 MiB of calendar content after decompression. If a calendar is damaged, the existing timetable stays intact. Embedded fixed offsets also work with localized time zone names used by some Outlook exports. Sub-daily recurrence, changes to all future occurrences in a series, and unrecognized time zones produce an import error. Course alarms remain with the original calendar.

### See list and task deadlines on one calendar

In the screenshot above, **February 22** starts with a **09:00–10:30** Signals and Systems lecture in room A201. The first lab preparation task is due at **17:00**, and its parent list is due at **18:00**. Choosing the date brings all three into the day’s agenda.

Set just a date or add an exact time. A task created from the calendar starts with the selected date. A task created inside a list starts in that list. In Settings, choose whether to show completed tasks and list deadlines independently, and whether the week starts on Monday or Sunday.

### Recurring tasks and reminders

In the task editor, pick a date, choose a time or type the exact minute. Choose **全天** (All Day) for a date-only deadline. Double-click an empty slot in Week or Day view to start a task with that date and half-hour already filled in.

Use the first deadline as occurrence one. Set an interval in days, weeks, months or years. Weekly rules support multiple weekdays. Monthly and yearly rules support a date or an ordinal weekday such as the last Friday. A yearly rule uses the month of the first deadline. Let a series run indefinitely, end on a date or stop after a total number of occurrences. The editor previews the actual dates before you save. [See the task editor](docs/screenshots/task-schedule.png)

For a reading log due every other Monday and Thursday, start on the first Monday, choose an interval of two weeks, then select both weekdays. Completing an occurrence keeps its history and creates the next outstanding task, which appears in the calendar and widget according to their filters. When you finish late, missed dates count toward the limit and the next deadline is the first one still in the future.

Set a reminder for the deadline itself, or for 5, 10, 15, or 30 minutes, one hour, or one day beforehand. For date-only tasks, choose the hour that reminders count back from. Leave the app running in the notification area to receive reminders while the main window is closed.

### Desktop widget

The widget sits on the desktop beneath ordinary app windows. The date header matches the lilac progress card in the main window. Beside the large day number, a pixel calendar marks today in purple and days with pending deadlines in green. A green stripe appears on today's purple square when something is due. Tasks appear below in deadline order by default. Click a task or list title to edit it. When you return to the desktop, a purple bookmark shows which item you opened. The bookmark clears when the item is completed or filtered out.

**To reorder widget items**, hold a task or list title for about 0.35 seconds until the row turns purple. Drag up or down and release at the insertion line. Pause near the top or bottom to scroll, or release outside the list to cancel. The widget still selects the earliest deadlines matching your filters and remembers the relative order you chose. The main window and calendar keep their own sorting. To start over, go to **Settings → Desktop → Reset to due date order**.

Click the large date to open today in the calendar. To see another day this month, hover over the month map to read the date and weekday, then click that cell. The main window opens on the selected date in your current month, week or day view. Deadline markers on the widget follow the widget's own filters.

When space is tight, the widget uses `!` for Important and `!!` for Urgent to leave room for titles and deadlines. Hover over a title to read the full title, deadline and task list. Check off a task on the card, or use the plus sign in the upper-right corner to create a task for today.

<img src="docs/screenshots/widget.png" alt="The desktop widget has a pixel calendar on its purple header. Green markers identify days with outstanding deadlines." width="326">

[View the date header in a narrow widget](docs/screenshots/widget-narrow.png) · [View the widget in Mac dark appearance](docs/screenshots/widget-dark.png)

Drag the header to move the widget or its lower-right corner to resize it. Width, height, and text size are independent. For example, you can fix the width and let the height follow the contents. Show 1–10 items across all dates, today, or the next seven days. You can also filter for Important and Urgent tasks or hide list deadlines.

## Interface design

The main window and desktop widget pair violet headers with ink outlines and offset shadows. The widget keeps the day, month and weekday on the left and the pixel calendar on the right. As the widget narrows, the calendar shrinks to leave room for the date. Green marks an unfinished task or visible list deadline. When something is due today, a green stripe shares the purple date marker. The main calendar uses green for deadlines in month, week and day views. [Visual reference – Loot Drop](https://www.loot-drop.io/)

In light mode, a lilac `#EEE0FF` sidebar frames a cream `#FFFCF7` workspace. Ordinary rows have short, pale shadows. The active row stands out with dark plum `#281735` text on `#A882FF` and a solid shadow. English body text uses medium weight, list names use semibold, and monospaced digits keep times aligned. The Chinese interface retains its pixel styling.

Date, time and repeat controls use squared edges. Pale lavender panels group related choices. The `#A882FF` accent marks selected weekdays and the current calendar view. The New Task button uses the same purple fill and dark text as the selected sidebar item. A separate outline follows keyboard focus as you Tab between controls. [Task editor](docs/screenshots/task-schedule.png) · [Mac dark appearance](docs/screenshots/task-schedule-dark.png)

A solid shadow sits below and to the right of each raised button. Hover to lift the face, press to push it down and release to let it rise again. The original click target stays in place. Calendar cells respond with color so you can scan across dates without moving the grid. Buttons still change color when your system reduces motion.

![The pointer hovers over Import, moves to Sources, presses it and moves away.](docs/screenshots/buttons.gif)

Outlined cards group tasks. At the top of Today, a lavender card pairs a spiral notebook and lime checkmark with a large count of completed tasks out of those due today. Checking off a task updates both the count and the progress bar.

![The Today view shows one of four tasks complete and a progress bar at 25 percent.](docs/screenshots/today-en.png)

Switch between Month, Week and Day with the calendar's segmented control. Click the period heading to jump to a date without leaving that view. In task and list editors, Today and Tomorrow indicate the current selection. Changing the date preserves any time you entered.

Month navigation remembers the day you picked. From January 31, the next two months land on the last day of February and then on March 31. Pick a new day to change that preference. In a narrow week view, jumping to a date brings its column into view. Hour labels stay visible as you scroll sideways.

| When you use the app | How the layout adapts |
| --- | --- |
| Planning in a wide window | Switch views and lists on the left. The center shows tasks or the month calendar. The right panel previews upcoming deadlines in task views and the selected day’s agenda in calendar view. |
| Using a small window or large text | A navigation button opens the collapsed sidebar. Long task titles wrap, and you can scroll to the day’s agenda. In a narrow Settings window, controls move below their labels. |
| Moving between displays with different scaling | The main window, editors, and widget redraw at the destination display’s pixel density. The app’s text size is adjustable separately, including date pickers and drop-down menus. |

Hover over either divider beside the center pane and drag left or right. Release to save that side’s width, press `Esc` to cancel, or double-click to restore automatic sizing. You can also focus a divider with `Tab`, move it with the arrow keys, and reset it with `Home`. Narrow windows temporarily shrink or hide panels. Widen the window to recover your preferred widths.

Drag rows up or down within **工作空间** (Workspace) or **我的清单** (My Lists). Release at the insertion line to place a row. Each group remembers its order. To move through a long list, drag toward the edge to scroll or hover over a paging button to change pages. Press `Esc` to cancel the drag.

| Windows shortcut | Action |
| --- | --- |
| `Ctrl + N` / `Ctrl + Shift + N` | Create a task / create a list |
| `Ctrl + F` | Focus the search box |
| `Ctrl + Z` | Undo the last checkmark change in the main task list. In a text field, undo typing as usual |
| `Ctrl + Enter` | Save in the task editor |
| `Win + D` | Show the Windows desktop and widget |

The title field takes focus when you create a task. With a Chinese input method, Space or Enter confirms a candidate. Enter adds a line in notes or advances to the next checklist step when editing steps.

## Settings

Choose **简体中文** or **English** under **Workspace → Language**. CKYTODO starts in Simplified Chinese on a fresh installation and remembers your choice between sessions. A backup carries the setting across computers. Task text, renamed lists, notes and imported events stay in their original language. System file pickers and permission prompts may follow your operating system’s language. [View Mac settings](docs/screenshots/settings-mac-en.png)

| Settings page | What you can change |
| --- | --- |
| 工作区 · Workspace | Language, text size (85%, 100%, 115%, 130%, or 150%), startup view, default sort order, compact task rows, month/week/day view, first day of the week, and calendar contents |
| 任务与提醒 · Tasks & alerts (Mac: Tasks) | Default list, priority, due date, and reminder for new tasks, plus the reminders switch and the reference hour for date-only tasks |
| 桌面与启动 · Desktop | Widget visibility, fixed or automatic width and height, item count, date range, priority filter, list deadlines, reset to due date order, and launch at sign-in |
| 数据与字体 · Data & Font | Export or restore a backup, open the local data folder, or import the Lemi pixel font |
| 个性化 · Personalize | Accent color, reduced motion, today’s progress, calendar panel, upcoming deadlines (3, 5, 8, or 10), sidebar counts, list names, tags, weekend shading, and widget text size, dot calendar, list names, priority badges, and row spacing |

In **Personalize**, choose Lilac, Rose, Apricot, or Mint for the main window and widget. Your list colors stay intact and green still marks days with deadlines. Hide the calendar panel to give tasks more space. Hidden tags remain searchable. **Reset only this page** restores the defaults for these 14 preferences.

<img src="docs/screenshots/personalize-en.png" alt="Personalize shows four accent previews and controls for motion, progress and the calendar panel." width="560">

Text size defaults to 100%. The widget follows the app unless you choose a separate text size in **Personalize**. Widget dimensions use Windows device-independent pixels (DIPs). In **Desktop**, choose **Reset widget size** to let the card fit its contents again.

<img src="docs/screenshots/settings-en.png" alt="Choose Simplified Chinese or English at the top of Workspace settings." width="560">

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
| Dec 11, 2026 | [v1.7.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.7.0) | Shipped timetable imports, calendar subscriptions, and month, week and day views on both platforms. Calendar sources and the selected view travel with backups. |
| Dec 11, 2026 | [v1.8.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.8.0) | Redesigned Today, editors, settings and the desktop widget. Added direct timetable import and date navigation from the calendar toolbar and period heading. |
| Dec 11, 2026 | [v1.8.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.8.1) | Windows and Mac can import multiple calendars from a ZIP timetable in one step. Each calendar keeps its time zone, recurring events and overlapping classes. |
| Dec 11, 2026 | [v1.9.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.9.0) | The month grid fills the workspace as the window resizes. Week and day timetables show class durations and overlapping events alongside task and list deadlines. |
| Dec 11, 2026 | [v1.9.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.9.1) | Restored the illustrated Today progress card, large task count and completion percentage on Windows and Mac. |
| Dec 11, 2026 | [v1.9.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.9.2) | Task and list deletion now uses an in-editor confirmation showing the item’s name and what happens to its contents. Cancel returns to the draft. |
| Dec 12, 2026 | [v1.10.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.10.0) | Start a task from a calendar time slot, pick its deadline, and preview custom repeat intervals, weekdays and end conditions. |
| Dec 12, 2026 | [v1.10.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.10.1) | Squared controls and distinct purple selection and focus states across task editors, settings and calendar views. |
| Dec 12, 2026 | [v1.10.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.10.2) | The desktop widget adopts squared controls and highlights today and the selected task or list in the app’s signature purple. |
| Dec 12, 2026 | [v1.10.3](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.10.3) | The desktop widget takes the form of a pixel planner with a two-ring date tile, a bookmark for the selected item and offset button shadows. |
| Dec 12, 2026 | [v1.10.4](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.10.4) | A violet poster-style header pairs a large day number with a pixel month map. A count ticket and ink rules frame the agenda. |
| Dec 12, 2026 | [v1.11.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.11.0) | Open a calendar day from the desktop date or month map. Hover over an entry to read its full title and deadline. |
| Dec 12, 2026 | [v1.11.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.11.1) | The calendar opens directly onto the imported timetable. Event details show the title, time, location and notes. Files and subscriptions are managed in Calendar Sources. |
| Dec 12, 2026 | [v1.12.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.12.0) | Violet poster-style workspaces on Windows and Mac. Green marks deadline dates in month, week and day views, and a larger pixel calendar on the desktop makes individual days easier to click. |
| Dec 12, 2026 | [v1.12.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.12.1) | Added offline backups without saved subscription addresses, tightened timetable, download and backup checks, and restricted the Mac widget’s access to system actions. |
| Dec 12, 2026 | [v1.12.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.12.2) | The desktop widget keeps the date and clickable pixel calendar side by side in narrow windows and at larger text sizes. |
| Dec 12, 2026 | [v1.13.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.13.0) | Create an independent task from an event occurrence. Week and Day views mark the current time, and Today scrolls to it. |
| Dec 15, 2026 | [v1.14.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.14.0) | Added instant switching between English and Simplified Chinese on Windows and Mac, including the desktop widget, calendar, editors, menus and reminders. |
| Dec 15, 2026 | [v1.14.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.14.1) | Bundled Space Grotesk and Space Mono for offline use in the main window and desktop widget on Windows and Mac. |
| Dec 15, 2026 | [v1.15.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.15.0) | Added hard shadows and hover and press feedback to buttons in the main window, editors and widget. Motion follows the system preference. |
| Dec 15, 2026 | [v1.15.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.15.1) | Brightened the violet sidebar and progress card. Increased the weight of English text, list names and time labels. Adjusted spacing for English navigation and count badges in narrow windows. |
| Dec 15, 2026 | [v1.15.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.15.2) | Restored the original purple hue while keeping the brighter sidebar, heavier English text and button motion. |
| Dec 17, 2026 | [v1.18.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.18.0) | Added personalization, list colors, resizable sidebars and drag ordering in the widget. Added search across fields, step progress, checkmark undo and protection for unsaved edits. Improved month navigation, narrow week views and large text in the widget. Windows preserves distinct backup versions before a restore. |

Before v1.6.0 shipped, a comparison on the same Windows PC used 20,000 sample tasks. Median latency fell from about **88 ms to 32 ms** across 18 workspace switches, and from **77 ms to 25 ms** across 12 switches between adjacent months. A dual-monitor check also confirmed that a 326-DIP widget rendered at 326 physical pixels wide at 100% scaling and 652 pixels at 200%.

## Local data and fonts

On Windows the data file and automatic backup live in `%LOCALAPPDATA%\Dayfold`. The folder retains its original name so earlier installations can upgrade in place. In **设置 → 数据与字体** (Settings → Data & Font), export a backup to move your data to another computer. Before restoring, CKYTODO saves the current data as a `.ckytodo` file and keeps a timestamped `.bak` if the automatic backup contains a different version. Older `.dayfold` backups can also be imported.

English headings and body text use **Space Grotesk**. Search fields, short labels and time displays in English use **Space Mono**. Both fonts are bundled with the Windows and Mac apps and work offline without a system font installation. [Font sources and licenses](third_party/fonts/manifest.json)

Chinese text uses the Lemi pixel typeface (乐米像素体) when available and falls back to system fonts for missing glyphs. If you have a copy of the Lemi TTF file, import it in **数据与字体** (Data & Font). Restart CKYTODO on Windows to apply it. On Mac it takes effect immediately. The typeface is provided by 杭州乐米网络科技有限公司. [Lemi Fonts](https://font.leminet.cn/)

[Windows build](build/build.ps1) · [Windows tests](tests/check.ps1) · [Mac build](mac/build.sh) · [Mac package](mac/package.sh) · [Cross-platform checks](.github/workflows/macos.yml)
