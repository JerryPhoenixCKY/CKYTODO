# <img src="assets/CKYTODO.png" width="42" alt=""> CKYTODO

[简体中文](README.md) · **English**　|　**v1.26.0** · Windows 10 / 11 · macOS 13+ (Apple Silicon)

**CKYTODO** puts your timetable, meetings and deadlines on one calendar. Organize tasks offline, check what is due from a desktop widget, or dictate one task and review the draft before saving. Your data lives on your computer. Voice input is optional and uses services you configure.

**[Download for Windows · MSI](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/CKYTODO-Setup.msi)**　·　**[Mac · Apple Silicon DMG](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/CKYTODO-macOS-arm64.dmg)**　·　[Standalone Windows EXE](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/CKYTODO.exe)

[Release notes](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.26.0) · [SHA-256 checksums](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/SHA256SUMS.txt) · [Native build and tests](https://github.com/JerryPhoenixCKY/CKYTODO/actions/runs/52197759712) · [All releases](https://github.com/JerryPhoenixCKY/CKYTODO/releases)

[Install](#installation) · [Accounts](#local-accounts-and-the-offline-workspace) · [Tasks](#tasks-and-lists) · [Trash](#bulk-deletion-and-trash) · [Voice](#voice-input) · [Calendar](#calendar-and-timetables) · [Recurrence](#recurring-tasks-and-reminders) · [Widget](#desktop-widget) · [Settings](#appearance-and-settings) · [Backups](#backups-and-migration) · [Fonts](#custom-interface-fonts) · [History](#development-history)

![The Windows Today view in Lilac. One of four tasks is complete. The calendar and upcoming deadlines appear on the right.](docs/screenshots/today-en.png)

**New in 1.26.0**　A pixel cat with a checklist welcomes you to CKYTODO. Pick from 24 avatars on Windows and Mac, including for existing accounts and the offline workspace.

## Installation

**First launch in Chinese?** Open **设置 → 工作区 → 界面语言** and click **English**. If Traditional Chinese is active, look for **設定 → 工作區 → 介面語言**. The language switch updates the window, editors, calendar, widget and reminders. Your tasks, notes, custom list names and imported events keep their original wording. [See the language selector](docs/screenshots/settings.png)

| Platform | First launch | Returning to the app |
| --- | --- | --- |
| [Mac · Apple Silicon](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/CKYTODO-macOS-arm64.dmg) | Apple Silicon (M series), macOS 13 Ventura or later. Open the DMG, drag CKYTODO to Applications, eject the image and open the app from Applications. | Use the menu bar icon to show the main window or desktop card. Press `⌘ ,` for Settings and `⌘ Q` to quit. |
| [Windows installer](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/CKYTODO-Setup.msi) | Windows 10 or 11 with .NET Framework 4.8 or later. Run the MSI to create two desktop shortcuts, **CKYTODO** and **CKYTODO 小组件**. | Open the widget shortcut to bring the card to the current screen. Use the system tray icon to reopen or quit the app. |
| [Standalone Windows app](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/CKYTODO.exe) | Run the EXE directly. Choose the MSI if you want desktop shortcuts. | Both versions use the same local data folder for your Windows account. |

**Opening the Mac app for the first time**　The app is ad-hoc signed and has not been notarized by Apple. If macOS reports an unidentified developer, verify the source and checksum first, then follow [Apple’s instructions for opening an individual app](https://support.apple.com/en-us/102445). Notifications, microphone access and launch at login follow your system permissions.

<details>
<summary>Verify the download</summary>

Open a terminal in your download folder. Compare the output of the appropriate command with the matching entry in [SHA256SUMS.txt](https://github.com/JerryPhoenixCKY/CKYTODO/releases/download/v1.26.0/SHA256SUMS.txt).

- Windows PowerShell　`Get-FileHash -LiteralPath .\CKYTODO-Setup.msi -Algorithm SHA256`
- macOS Terminal　`shasum -a 256 CKYTODO-macOS-arm64.dmg`

</details>

### The Mac workspace

![CKYTODO for Mac in Dusk. The left sidebar holds workspaces and lists, the center shows today's progress and tasks, and the right panel previews deadlines.](docs/screenshots/mac-today-en.png)

The screenshots use sample tasks and classes. Mac images show a preview of the app’s interface. The voice walkthrough uses simulated recording and sample recognition results.

## Local accounts and the offline workspace

| Windows sign-in | Mac registration | Account panel |
| --- | --- | --- |
| <img src="docs/screenshots/account-login-en.png" width="320" alt="Sign in locally or open the offline workspace"> | <img src="docs/screenshots/mac-account-en.png" width="320" alt="Select a pixel avatar for a new account on Mac"> | <img src="docs/screenshots/account-profile-en.png" width="255" alt="Name, avatar, storage status and sign-out control"> |

1. **Create a local account.** Select **Register**, pick an avatar, enter your username and confirm a password of at least eight characters. Use the eye button to check your entry. Switching windows hides the password again. Each account gets its own tasks, calendar, Trash, backups and preferences on this computer.
2. **Find your previous tasks.** Open the offline workspace without a password to see data from earlier versions. New accounts start empty. To copy tasks into an account, export a backup from the offline workspace, then sign in and restore it. Restoring replaces the active tasks in the destination and leaves the original workspace intact.
3. **Switch users.** Select your name and avatar at the bottom of the left sidebar. In compact mode, select the avatar. Closing the main window may leave the app running, so sign out before leaving a shared computer.
4. **Change your avatar.** Select your sidebar avatar. On Windows, choose **Change avatar**. On Mac, the picker opens right away. Browse with the arrows or use the die to pick a different character at random. A green check marks your choice. Select **Save avatar** to keep it or close the panel to discard it. Each local account and the offline workspace remember their own choice.

| Classics, Animals, Snacks and Fantasy | Choosing a new avatar |
| --- | --- |
| <img src="docs/screenshots/avatars.png" width="445" alt="All 24 pixel avatars including Cat, Capybara, Pudding and Dragon"> | <img src="docs/screenshots/account-picker-en.png" width="390" alt="Previewing Dragon from the Fantasy collection before saving"> |

Local accounts work offline on one computer. There is no online password recovery. Sign-in controls access in the app. The planner files and exported backups are unencrypted. Use separate operating system accounts on a shared computer and keep backups private. Anyone using the same operating system account can open the offline workspace.

**Cloud sign-in is disabled in this release.** No account data is uploaded. Google, Apple, WeChat, Facebook and SMS sign-in require configured services. WeChat needs a compatible identity broker and SMS needs a messaging provider. See the [deployment and verification guide](supabase/README.md).

## Tasks and lists

**Capture a task first.** Click **New Task** or press `Ctrl + N` on Windows or `⌘ N` on Mac. A title is enough to save. Use Inbox for things you want to sort later. Start from a list to preselect it, or from the calendar to bring in the selected date.

| Goal | How it works |
| --- | --- |
| Plan the day | Today separates overdue, due today and completed items. The progress card counts tasks due today and updates as you check them off. |
| Look ahead | Open Next 7 Days or select a date in the mini calendar. Green marks days with pending deadlines. |
| Prioritize | Choose Normal, Important or Urgent. The Important view collects unfinished tasks in the last two groups. Sort by due date, priority or creation time. |
| Break down a project | Give each task checkable steps such as “Label the charts” and “Check the error analysis”. A progress count appears on the row. Add multiline notes and tags that work across lists. |
| Separate work and personal lists | Click the plus beside My Lists. Pick one of ten colors, enter a six-digit hex code on Windows or use the color picker on Mac. Revert before saving to recover the previous color. |
| Track two deadlines | The lab report is due at 17:00, while the entire Lab project list is due at 18:00. The calendar shows both. Editing one preserves the other. |

| List color and deadline | Search across fields |
| --- | --- |
| <img src="docs/screenshots/list-colors-en.png" width="350" alt="Editing the color and deadline of the Lab project list"> | <img src="docs/screenshots/search-en.png" width="500" alt="Search results include matches inside steps"> |

**Find a detail.** Press `Ctrl + F` or `⌘ F` and separate terms with spaces. A query such as `Study calibration` can match a list name and a step in the same task. Search also checks titles, notes and tags, even when tags are hidden.

**Undo an accidental checkmark.** Check off or reopen a task in the main list and you have **eight seconds** to undo. If completion created the next occurrence, undo removes the new copy and restores the prior widget order. Changing views, editing the search or saving another change ends that undo window.

Closing an edited task or list lets you return to the unsaved draft. Deleting a custom list moves its tasks to Inbox.

### Bulk deletion and Trash

Open **Completed → Bulk delete**. Pick individual tasks or select all pages, check the count, then confirm the move to Trash. Only completed tasks move. Upcoming occurrences, list deadlines and imported calendar events stay in place.

![Select completed tasks across pages and review the count before moving them to Trash.](docs/screenshots/bulk-delete-en.png)

In **Settings → Trash**, check how much time remains, restore one or all tasks, or confirm permanent deletion. Restored tasks keep their completion status, steps, notes and deadlines. If the original list is gone, the task returns to Inbox.

Trash keeps tasks for **30 days** from the moment you delete them, whether individually or in bulk. Expired tasks are permanently deleted automatically. If CKYTODO was closed when a task expired, cleanup runs at the next launch. Manual backups and offline exports omit Trash. Earlier exports remain unchanged.

<p align="center"><img src="docs/screenshots/trash-en.png" width="560" alt="Trash with list names, completion status, remaining time and restore buttons"></p>

## Voice input

Click the microphone at the right end of the name field in **New Task**. The recording panel lists seven details you can mention. Use as many as you need, in any order. If setup is incomplete, the panel links directly to Settings. Manual entry works without an API key.

<img src="docs/screenshots/voice-guide-en.png" width="430" alt="Windows recording panel with a timer, cancel button and seven field labels">

| In-place recording guide | Editable task draft |
| --- | --- |
| <img src="docs/screenshots/mac-mic-en.png" width="420" alt="Mac microphone button, recording timer and seven field labels"> | <img src="docs/screenshots/mac-draft-en.png" width="355" alt="Draft showing a weekly Monday meeting, urgent priority, a ten-minute reminder and two steps"> |

1. **Describe one task.** Mention its list, place, time, priority, recurrence, reminder, steps or tags. Choose a multilingual transcription model with automatic detection to speak English or Mandarin regardless of the interface language. “Study list”, “学习清单” and “學習清單” can all refer to the built-in Study list.
2. **Click again to stop and process.** Each recording is limited to five minutes. At the limit you still confirm before sending. Press `Esc` during recording to discard. If the service fails, use the retry or settings action in the popover.
3. **Check the result.** Review the first due date, the selected weekdays and the preview of upcoming dates. If more than one list matches, the app keeps your selection and asks you to check it. The task is saved only when you click **Create Task**.

CKYTODO trims clear silence at the start and end of the recording while keeping pauses between phrases. After transcription, it can fill some short commands with an explicit day, time and single action locally. Other requests, including repeats, reminders, priorities and spoken corrections, go to your configured extraction model. Relative dates use the local time when recording stopped, even if the response or a retry arrives after midnight.

### Configure Voice & AI

Open **Settings → Voice & AI**. Transcription and task extraction can use different providers.

| Stage | Supported API formats | What the provider receives |
| --- | --- | --- |
| Transcription | OpenAI-compatible audio transcription or Google Gemini | The recording |
| Task extraction, when needed | OpenAI Chat Completions and compatible APIs, OpenAI Responses, Claude Messages, DeepSeek or Google Gemini | Transcript, local time, calendar reference and instructions for filling in a task |

| Windows settings | Mac settings |
| --- | --- |
| <img src="docs/screenshots/voice-api-en.png" width="410" alt="Windows voice service, task extraction and model discovery controls"> | <img src="docs/screenshots/mac-api-en.png" width="365" alt="Mac service settings with editable model IDs"> |

- Select a format, enter a base URL or full endpoint, and put the API key in its own field. Compatible formats can share a URL and key. Pair Claude or DeepSeek with a separate transcription service.
- Choose a preset, use **Fetch models** to query the provider, or enter the model ID directly. Check that the model supports the chosen operation and is available to your account. Save settings and return to your draft.
- Your providers may charge for processing and retain requests. Credentials are stored under the current Windows user with encryption or in the macOS Keychain. You can clear them from Settings. Task backups omit the voice service configuration and keys.

## Calendar and timetables

**One day in three views.** In this example, December 18 starts with a circuit lab. There is a report due at 17:00 and a separate deadline for the entire project at 18:00. Switch views to see how that day fits into the week.

![Week view with classes, tasks, all-day entries and a red current-time line.](docs/screenshots/week-en.png)

| Month · spot busy days | Day · see the time available |
| --- | --- |
| <img src="docs/screenshots/calendar-en.png" width="450" alt="Month grid with the selected day's agenda on the right"> | <img src="docs/screenshots/day-en.png" width="450" alt="Day view with blocks for timed classes and tasks"> |

- **Month** fills the available workspace as you resize. Select a day to read its agenda, or click the date heading to jump. Moving forward from January 31 through February brings you back to March 31.
- **Week** shows one column per day. Events are drawn to duration, overlaps appear side by side, and all-day entries and date-only deadlines stay at the top. The hour scale stays visible as you scroll sideways.
- **Day** expands one date into a single column. A red line marks the current time. Click Today to return to the current hours. Double-click an empty slot in Week or Day to start a task at the selected hour or half-hour.
- **Turn an event into a task.** Open a class and click **Create Task** to copy its title, start time and location. Rename it “Prepare for circuit lab” and move the deadline earlier. An all-day event brings in just the date. The new task is independent of the original calendar and its recurrence.

<details>
<summary>See Month, Week and Day on Mac</summary>

![Mac month grid and the selected date](docs/screenshots/mac-month-en.png)
![Mac week timetable showing classes and deadlines together](docs/screenshots/mac-week-en.png)
![Mac day view and current time](docs/screenshots/mac-day-en.png)

</details>

### Import a file or subscribe

| What you have | What to do |
| --- | --- |
| A school ZIP archive | Choose **Calendar → Import** and select the ZIP directly. CKYTODO groups all `.ics` and `.ICS` files in its folders as one source. Reimport the same filename to replace it. |
| A single `.ics` file | Import [iCalendar](https://datatracker.ietf.org/doc/rfc5545/) events for offline viewing. Timed events respect time zones. All-day events keep their dates. |
| An HTTPS or `webcal://` feed | In **Sources**, paste a direct calendar feed such as a Canvas Calendar Feed. Refresh or remove it there. Opening Calendar checks subscriptions at least six hours old. The last successful copy stays available offline. |

| Manage timetable sources | Create a task from a class |
| --- | --- |
| <img src="docs/screenshots/sources-en.png" width="390" alt="Importing a timetable, subscribing to a calendar and removing a source"> | <img src="docs/screenshots/event-task-en.png" width="400" alt="Circuit lab details and Create Task action"> |

**Try a sample.** [Download the example timetable](https://raw.githubusercontent.com/JerryPhoenixCKY/CKYTODO/main/docs/examples/spring-timetable.ics), import it and go to the week of **February 22, 2027**. Look for the Monday lecture, alternating Wednesday lab and Friday all-day event. The following Monday lecture moves to March 2. March 8 is cancelled. The example uses China Standard Time.

<details>
<summary>Supported schedules, import limits and troubleshooting</summary>

- Daily, weekly, monthly and yearly recurrence, end dates, occurrence counts, exceptions, extra sessions and cancellations are supported. Hourly rules, changes to all future occurrences in one exception, and unrecognized time zones are unsupported.
- Up to 32 sources, each with up to 2 MiB of calendar data. A ZIP may contain up to 128 calendar files, with a 16 MiB archive limit and a combined 2 MiB of expanded calendar data. A failed import preserves the previous timetable.
- For a screenshot, spreadsheet or page requiring sign-in, export ICS or obtain a feed URL first. Imported events are read-only. Manage class changes and class alerts in the original service.
- [Export from Google Calendar](https://support.google.com/calendar/answer/37111) · [Get a feed from Canvas](https://community.instructure.com/en/instructure/kb/articles/662804-how-do-i-view-the-calendar-ical-feed-to-subscribe-to-an-external-calendar)

</details>

## Recurring tasks and reminders

Use a quick date, a calendar picker, a time preset or an exact time typed to the minute. Choose **All day** to keep only the date. The first due date counts as occurrence one. A preview shows the next dates before you save.

| Example | Set it up |
| --- | --- |
| Review every three days | Choose Daily and set the interval to 3. |
| Report every other Monday and Thursday | Choose Weekly, set the interval to 2 and select both weekdays. Stop after 8 occurrences to include the first in the total. |
| Close the books on the last Friday each month | Choose Monthly, then select the last Friday by weekday. You can also select a fixed day of the month. |
| Renew a membership annually | Choose Yearly. The first deadline sets the month. Repeat indefinitely, end on a date or set a total count. |

<p align="center"><img src="docs/screenshots/task-schedule-en.png" width="490" alt="Every other Monday and Thursday at 14:30 for eight occurrences with a 15-minute reminder"></p>

Completing an occurrence keeps its history and creates the next task. If you finish late, missed dates count toward the total and the next task starts at the next future occurrence.

**Reminders** can fire at the deadline or 5, 10, 15 or 30 minutes, one hour or one day in advance. For all-day tasks, choose a reference hour under Settings → Tasks & alerts. Closing the main window leaves reminders running in the background. Quitting the app stops them.

## Desktop widget

The card stays beneath ordinary windows. Use `Win + D` on Windows or the menu bar icon on Mac to find it. Click an item to edit it, check off a task in place, or use the plus button for a new task due today.

| Windows · Lilac | Mac · Dusk |
| --- | --- |
| <img src="docs/screenshots/widget-lilac-en.png" width="326" alt="Windows card with independent list and task deadlines"> | <img src="docs/screenshots/mac-widget-en.png" width="326" alt="Mac widget with the Dusk sky and dot calendar"> |

- **Jump to a date.** Click the large date for today or a dot for another day. Green marks deadlines that match the widget filters.
- **Set your own order.** Hold an item title for about 0.35 seconds, drag it to the insertion line and release. Move to an edge to scroll or release outside the list to cancel. The main window keeps its own sort. Choose **Reset to due date order** under Desktop to start over.
- **Resize the card.** Drag its header to move it and the lower-right corner to resize. Width and height can be fixed or automatic independently. Set a separate text size for the widget. Narrow cards use `!` for important tasks and `!!` for urgent ones. Hover for details.
- **Choose what appears.** Show 1–10 items from all dates, today or the next seven days. Limit the card to important and urgent tasks or hide list deadlines. The app takes the earliest deadlines that match your filters and applies your saved relative order. [Widget settings](docs/screenshots/widget-settings-en.png)

## Appearance and settings

On Windows and Mac, open **Settings → Personalize → Color theme** to switch between six palettes. The main window, calendar, editors, dialogs and desktop widget update together. Lists keep their own colors, so you can still recognize a project after switching themes.

### v1.24.1 · Arcade and Mono

**Arcade** highlights the current selection in gold. Buttons turn bright orange on hover. In the warm yellow sidebar, teal headings separate the workspace from your lists, and apricot badges show the task counts.

![Today in Arcade. The gold progress card shows one of four tasks complete. Green dates in the calendar mark upcoming deadlines.](docs/screenshots/theme-arcade-en.png)

**Mono** pairs a grayscale workspace with mint accents on the progress bar, notebook checkmark and calendar deadlines. Coral red labels make urgent tasks easy to spot in a long list.

![The same tasks in Mono. The selected view has white text on black, the lab report is marked urgent and each list keeps its colored square.](docs/screenshots/theme-mono-en.png)

| Arcade · Desktop widget | Mono · Desktop widget |
| --- | --- |
| <img src="docs/screenshots/widget-arcade-en.png" width="326" alt="Arcade widget with a gold date header, teal task count and apricot Important label"> | <img src="docs/screenshots/widget-mono-en.png" width="326" alt="Mono widget with mint deadline dots and a red Urgent label"> |

### Four more themes

Lilac, the default theme, pairs `#A882FF` with a light purple sidebar and warm paper. Dusk adds pixel clouds and stars to the progress card and the widget header. Click a widget below to see the matching workspace.

| Lilac | Blue | Hermès Orange | Dusk |
| --- | --- | --- | --- |
| [<img src="docs/screenshots/widget-lilac-en.png" width="192" alt="Lilac widget">](docs/screenshots/today-en.png) | [<img src="docs/screenshots/widget-blue-en.png" width="192" alt="Blue widget">](docs/screenshots/theme-blue-en.png) | [<img src="docs/screenshots/widget-orange-en.png" width="192" alt="Hermès Orange widget">](docs/screenshots/theme-orange-en.png) | [<img src="docs/screenshots/widget-dusk-en.png" width="192" alt="Dusk widget">](docs/screenshots/mac-today-en.png) |

### Motion and layout

Square buttons have dark outlines and solid shadows. They lift on hover and press into their shadows without changing their click target. Turn on **Reduce motion** to keep color feedback while buttons stay still. [Design reference](https://www.loot-drop.io/)

![Hover and press feedback on the calendar toolbar](docs/screenshots/buttons.gif)

**Arrange your workspace.** Drag rows within Workspace and My Lists to reorder each group. Drag either sidebar boundary to set its width. Press `Esc` to cancel or double-click to restore automatic sizing. Focus a divider with `Tab` to adjust it with the arrow keys or reset it with `Home`. Sidebars contract on smaller screens and recover their saved widths as space returns.

| Settings page | Available controls |
| --- | --- |
| Workspace | Language, text size from 85% to 150%, start page, sorting, compact rows, calendar view, first weekday and visible deadlines |
| Tasks & alerts | Default list, priority, due date and reminders, the all-day reference hour and the master reminder switch |
| Desktop | Widget visibility, dimensions, item count, filters, reset order and launch at login |
| Data & font | Choose, import and preview fonts per language, create backups and offline copies, restore data and open the data folder |
| Personalize | Six themes, motion, progress card, side panel, 3 / 5 / 8 / 10 upcoming items, counts, list names, tags, weekend tint, widget text size and visible details. This page can be reset independently. |
| Voice & AI | API formats, addresses, keys, model discovery, custom IDs and clearing credentials |
| Trash | Check remaining time, restore one or all tasks, delete permanently or empty Trash |

| Workspace and language | Themes and layout |
| --- | --- |
| <img src="docs/screenshots/settings-en.png" width="390" alt="Language selection, text size and calendar preferences"> | <img src="docs/screenshots/personalize-en.png" width="390" alt="Six theme choices and individual display controls"> |

[Traditional Chinese workspace](docs/screenshots/today-hant.png) · [Traditional Chinese settings](docs/screenshots/settings-hant.png)

### Keyboard shortcuts

| Action | Windows | Mac |
| --- | --- | --- |
| New task / list | `Ctrl + N` / `Ctrl + Shift + N` | `⌘ N` / `⌘ ⇧ N` |
| Search | `Ctrl + F` | `⌘ F` |
| Undo a checkmark in the main list | `Ctrl + Z` | `⌘ Z` |
| Select all completed tasks in bulk mode | `Ctrl + A` | `⌘ A` |
| Save an edit | `Ctrl + Enter` | `⌘ Return` |
| Dismiss a popover or cancel a drag | `Esc` | `Esc` |

## Backups and migration

On the original computer, export a backup from **Settings → Data & font**. Copy it to the other computer and choose **Restore backup**. Windows and Mac can exchange backups in either direction. Restoring replaces the current data, so back up the destination first. Later changes require another manual transfer.

- **Export backup** includes tasks, lists, steps, recurrence, reminders, schedules, refreshable subscription URLs and shared preferences.
- **Export offline copy** removes the saved subscription URLs. Tasks, notes and original event content can still include private details or meeting links. Check the contents before sharing.
- Configure voice services and system permissions separately on each computer. Mac data lives in `~/Library/Application Support/CKYTODO`.

<p align="center"><img src="docs/screenshots/backup-en.png" width="590" alt="Full backup, offline copy and restore actions"></p>

## Development history

Early development focused on two everyday needs. The calendar needed to show each project’s deadline alongside its tasks, and the desktop needed to show what was due at a glance. Once the Windows installer and desktop card were in place, subsequent releases addressed text size, widget dimensions, sidebar ordering, and slow navigation in large task collections.

<details>
<summary>View the release timeline and earlier performance measurements</summary>

Dates refer to the original builds. **Windows archive** entries provide the original EXE and an MSI repacked with the same installer template. Complete source and verified Mac installers were unavailable for these builds. Their automatic source archives contain only release notes and checksums. Older builds may discard newer data. Use the [latest release](https://github.com/JerryPhoenixCKY/CKYTODO/releases/latest) for everyday work.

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
| Dec 15, 2026 | [v1.15.3](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.15.3) | The main window and widget pair a lilac sidebar with warm paper and dark outlines. Purple marks today and selections. Green marks days with open tasks. |
| Dec 15, 2026 | [v1.16.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.16.0) · Windows archive | The Personalize page adds controls for the theme, motion, Today card, side preview, weekend tint, widget text size and visible details. |
| Dec 15, 2026 | [v1.16.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.16.1) · Windows archive | Choose a list color from the new palette or enter a six-digit hex value. |
| Dec 15, 2026 | [v1.16.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.16.2) · Windows archive | Resize either sidebar independently. Widths are saved. Double-click the divider to reset it or adjust it with the keyboard. |
| Dec 17, 2026 | [v1.16.3](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.16.3) · Windows archive | The dotted handles are gone. Drag directly on a sidebar divider to resize it. |
| Dec 17, 2026 | [v1.17.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.17.0) · Windows archive | Press and hold a task in the widget, then drag it up or down. Reset the order in Settings to sort by deadline again. |
| Dec 17, 2026 | [v1.17.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.17.1) · Windows archive | The sidebar still scrolls with its vertical scrollbar hidden. The desktop widget switch uses a square design. |
| Dec 17, 2026 | [v1.17.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.17.2) · Windows archive | The widget switch drops the black outline. Color and thumb position show whether it is on. |
| Dec 17, 2026 | [v1.18.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.18.0) | Added personalization, list colors, resizable sidebars and drag ordering in the widget. Added search across fields, step progress, checkmark undo and protection for unsaved edits. Improved month navigation, narrow week views and large text in the widget. Windows preserves distinct backup versions before a restore. |
| Dec 17, 2026 | [v1.19.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.19.0) · Windows archive | Turn a spoken description into an editable task draft. Review the time, priority and recurrence before creating the task. |
| Dec 18, 2026 | [v1.19.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.19.1) · Windows archive | Record inside the task editor with an example and setup shortcut. Voice API and model configuration move into Settings. |
| Dec 18, 2026 | [v1.20.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.20.0) · Windows archive | Choose from several API formats, fetch available models from a provider or enter a custom model ID. |
| Dec 18, 2026 | [v1.20.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.20.1) · Windows archive | Theme colors extend to the main window, editors, calendar and widget. Blue replaces the pink theme. |
| Dec 18, 2026 | [v1.20.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.20.2) · Windows archive | Hermès Orange and Dusk join the palette. Dusk adds pixel skies to the progress card and widget header. |
| Dec 18, 2026 | [v1.21.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.21.0) | Added Traditional Chinese, English and Mandarin voice drafts, configurable speech and extraction models, and four coordinated themes for Windows and Mac. Verified the universal Mac app on Apple silicon and Intel and tested backup transfers between platforms. |
| Dec 18, 2026 | [v1.21.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.21.1) | Traditional Chinese uses Microsoft JhengHei UI on Windows and PingFang TC on Mac. Changing languages updates the typeface in the main window, settings, editors and widget. |
| Dec 18, 2026 | [v1.22.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.22.0) | Choose a system font or import TTF and OTF files in Settings → Data & font. Preview your own text and save a font for each language. The main window and widget update immediately. |
| Dec 18, 2026 | [v1.23.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.23.0) | Select completed tasks across pages or select all. Restore individual or bulk deletions from Settings → Trash. Tasks are permanently deleted after 30 days. |
| Dec 20, 2026 | [v1.24.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.24.1) | Choose Arcade or Mono in Settings → Personalize → Color theme. The main window, calendar, editors and desktop widget update together, and lists keep their own colors. |
| Dec 20, 2026 | [v1.24.2](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.24.2) | The recording panel shows seven task fields. Some short commands with an explicit date and time now fill the draft immediately after transcription, saving one API request. |
| Dec 20, 2026 | [v1.25.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.25.0) | Windows and Mac now support local accounts. Choose a pixel avatar at registration and switch profiles from the bottom of the sidebar. Older tasks stay in the offline workspace. |
| Dec 20, 2026 | [v1.25.1](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.25.1) | Mac releases now require an Apple Silicon Mac with macOS 13 or later. Windows 10 and 11 remain supported. |
| Dec 28, 2026 | [v1.26.0](https://github.com/JerryPhoenixCKY/CKYTODO/releases/tag/v1.26.0) | A pixel cat with a checklist welcomes you to CKYTODO. Pick from 24 avatars on Windows and Mac, including for existing accounts and the offline workspace. |

Before v1.6.0 shipped, a comparison on the same Windows PC used 20,000 sample tasks. Median latency fell from about **88 ms to 32 ms** across 18 workspace switches, and from **77 ms to 25 ms** across 12 switches between adjacent months. A dual-monitor check also confirmed that a 326-DIP widget rendered at 326 physical pixels wide at 100% scaling and 652 pixels at 200%.

</details>

## Local data and fonts

On Windows the offline workspace remains in `%LOCALAPPDATA%\Dayfold`. Each local account has its own folder under `%LOCALAPPDATA%\CKYTODO\Accounts\local`. In **Settings → Data & Font**, export a backup to move your data to another computer. Before restoring, CKYTODO saves the current data as a `.ckytodo` file and keeps a timestamped `.bak` if the automatic backup contains a different version. Older `.dayfold` backups can also be imported.

### Custom interface fonts

1. Choose the interface language in **Settings → Workspace**, then open **Data & font**. Pick an installed font or use **Import font** to select one or more TTF or OTF files up to 64 MiB each. On Windows, you can also drag files into the font panel.
2. Type your own sample text to compare fonts. **Apply font** updates the workspace and desktop widget immediately. Simplified Chinese, Traditional Chinese and English each remember their own selection.
3. **Restore default** switches back to the original typeface. Imported fonts stay in the local app folder, outside system fonts and task backups. Removing an unused font keeps the original file intact.

Traditional Chinese defaults to Microsoft JhengHei UI on Windows and PingFang TC on Mac. Simplified Chinese prefers [Lemi Pixel](https://font.leminet.cn/) when available. English uses the bundled **Space Grotesk** and **Space Mono** fonts. [Font sources and licenses](third_party/fonts/manifest.json)

[Windows build](build/build.ps1) · [Windows tests](tests/check.ps1) · [Mac build](mac/build.sh) · [Mac package](mac/package.sh) · [Cross-platform checks and releases](.github/workflows/macos.yml)

Changes to the app on `main` ship automatically after both platforms pass verification. The patch number increases unless a higher version is specified. Each release refreshes download links, highlights and release history in both guides. Use the [bilingual release notes example](docs/releases/1.24.1.json) to include feature details and screenshots. Documentation-only changes do not create a release.
