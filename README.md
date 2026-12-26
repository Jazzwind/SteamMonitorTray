<a name="readme-top"></a>
<details name="readme-language" open>
<summary><strong>English</strong></summary>

<a name="english"></a>

<!-- ENGLISH_GUIDE_START -->
<div align="center">
  <h1>SteamMonitorTray</h1>
  <h3><strong>English</strong> · <a href="#user-content-chinese">简体中文</a></h3>
  <p><strong>A Windows tray companion built for <a href="https://github.com/misiektoja/steam_monitor">misiektoja/steam_monitor</a>.</strong></p>
  <p>Native PowerShell · Multiple profiles · Engine updates and rollback · Windows startup · Six interface languages</p>
</div>

SteamMonitorTray manages real PowerShell sessions around the existing `steam_monitor` command. Hide a window without interrupting monitoring, restore the same output later, and stop gracefully from the tray.

## Upstream and acknowledgments

The monitoring engine is **[steam_monitor](https://github.com/misiektoja/steam_monitor)**, created and maintained by **[misiektoja](https://github.com/misiektoja)**. Steam activity detection, notification delivery and monitoring history are provided by that project. Thank you to misiektoja and its contributors for making this tool available and maintaining its documentation.

SteamMonitorTray launches a separately installed monitor. Starting with v1.5.0, you can check for official [PyPI releases](https://pypi.org/project/steam-monitor/) and switch versions from the tray. Each profile starts in manual mode. See the [upstream documentation](https://misiektoja.github.io/steam_monitor/) for monitor configuration and troubleshooting.

## Requirements

- Windows 10 or 11 with .NET Framework 4.8.
- Windows PowerShell 5.1 and PSReadLine 2.0 or newer.
- Python and an installed `steam_monitor` command. The optional engine updater needs Python 3.9 or newer with `venv` and `pip`.
- An existing `steam_monitor.conf` containing a saved default target, plus a `.env` file for credentials when applicable.

This is an independent companion, not an official Valve application.

## Getting started

### Build from source

Open PowerShell in the project folder:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The build uses the .NET Framework C# compiler supplied with Windows. No .NET SDK or NuGet download is needed. Run `bin\SteamMonitorTray.exe` after building. Close the running tray application gracefully before rebuilding its executable. To build separately while the current version keeps running, use `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -OutputDirectory .\artifacts\preview\bin`.

For a portable release, extract the ZIP and run `SteamMonitorTray.exe` directly. Python and the upstream monitor must still be installed separately.

To upgrade the tray app, quit the old copy normally and extract all files into the same application folder. Keep `SteamMonitorTray.Monitor.exe`, `SteamMonitorTray.exe.config` and both Python helpers beside the tray executable. Open `SteamMonitorTray.exe` to start the app. Existing settings, startup registration and monitoring data remain in their current locations.

### Add an existing monitoring profile

If the profile list is empty, click **Add existing profile…** and select the folder that already contains `steam_monitor.conf`. This is the monitor’s existing data folder, not SteamMonitorTray’s source folder. The app fills the config path, same-folder `.env` when available, and detected monitor executable.

| Field | What to select |
| --- | --- |
| Profile name | Any tray display name, such as “Main profile”. Do not enter a SteamID here. |
| Working folder | Usually the folder containing the existing monitoring config. |
| Config file (.conf) | Your existing `steam_monitor.conf`, with its saved target and notification settings. |
| Secrets file (.env) | Usually `.env` in the same folder. Leave blank only when credentials are supplied by environment variables. |
| Monitor program (.exe) | Installed `steam_monitor.exe`, not this tray app, PowerShell or Python. |
| Automatically monitor this profile when the app starts | Enable this to begin monitoring when the tray application opens. Windows startup registration is a separate option. |

Detected PowerShell and Python paths usually need no changes. If the monitor executable is not detected, run `Get-Command steam_monitor | Select-Object -ExpandProperty Path` in PowerShell and select the returned executable.

Click **Save**. Profiles selected for automatic monitoring during first-run setup start automatically. Existing profiles can be selected without adding them again. Credentials, targets and monitoring history remain in their original files.

An optional command-line import is available while the app is not running:

```powershell
.\install.ps1 -ProfileDirectory 'D:\SteamProfiles\Primary'
```

Add `-NoStartup` to import without registering Windows startup. The example path is fictional.

### LG TV Companion and the monitor process

**Keep the original `Scripts\steam_monitor.exe` selected.** With a compatible 64-bit CPython installation, v1.5.1 runs the monitor inside **`SteamMonitorTray.Monitor.exe`**. Look for that image in Task Manager → Details. The tray reads the verified ZIP entry in your existing pip launcher, so its path can still appear in the command line. This avoids the [process name match in LG TV Companion 5.7.0](https://github.com/JPersson77/LGTVCompanion/blob/v5.7.0/LGTV%20Companion%20User/Daemon.cpp#L1291-L1360) without changing streaming settings or renaming the launcher.

Python still sees the selected environment’s `python.exe` as `sys.executable`. Short-lived Python processes can appear during checks and updates. If the launcher passes verification but the dedicated host cannot use that Python runtime, the tray reports compatibility mode and runs the same ZIP entry under `python.exe`. Neither mode starts a `steam_monitor.exe` process.

This applies to automatic starts, retries, trial versions, rollback and the `steam_monitor` command in the dedicated PowerShell, including `--version`. For this profile, typing the bare name `steam_monitor.exe` there uses the same command. Running the EXE by path or outside the tray can still trigger LG.

Standard pip virtual environments and system installs are supported when their launcher and interpreter can be verified. A per-user install also needs the matching base Python and standard user site. The isolated interpreter ignores `PYTHONPATH` and does not load user-site startup hooks. An unrecognized same-name EXE is blocked with a console message. Select a supported pip installation in that case. Other custom filenames still launch directly. The source tree includes compatibility and test notes in `docs/LG_COMPANION.md`.

### Update or roll back the monitoring engine

Open **Monitoring engine updates…** from the tray and select a profile. Click **Check for updates** to compare the installed version with the latest stable `steam-monitor` release. The **Update mode** takes effect immediately for the selected profile. Update SteamMonitorTray itself separately using the portable ZIP.

| Mode | What happens while the tray is running |
| --- | --- |
| Check manually (default) | You decide when to check and install. |
| Check daily and notify me | The tray checks daily and lets you decide whether to install. |
| Check daily and update automatically | The tray can switch a running profile to a newer release. It leaves stopped profiles stopped. |

**Before updating**, start the profile from the tray. Both **Update now** and automatic installation require a running session. The updater verifies the installed program against the official PyPI wheel. It skips Git checkouts, custom builds and installations it cannot verify. Compatible pip launchers can still run local builds.

The updater contacts `pypi.org` and `files.pythonhosted.org`, checks package SHA-256 hashes and prepares a separate Python virtual environment. It copies supported runtime dependencies from the current installation and checks compatibility with the configuration, output paths, existing CSV headers and saved games snapshot. A release that requires additional packages or newer dependencies may need a separate manual installation. If preparation fails, the existing monitor keeps running.

**During the switch**, expect a brief interruption. The tray backs up its settings, closes the selected session gracefully and starts the new executable using the same working folder, `.conf`, `.env` and history paths. The Python executable used for configuration checks stays unchanged. If a busy PowerShell session blocks the switch, finish or clear the pending command. If the switch remains paused, type `exit` at the idle prompt in that dedicated window.

**The next 120 seconds are a live trial.** The monitor can write events and send notifications as usual. The process must stay running. When games library tracking is enabled, its snapshot must also refresh within the trial. These checks cannot confirm that notifications reached their destination.

**To go back**, select the running profile, check **Rollback version** and click **Roll back**. If startup or the trial fails, the tray attempts to restore the previous executable automatically. An interrupted trial is recovered when the tray reopens. Automatic updates skip a failed or rolled-back release. You can retry it manually. Keep the previous installation in place for rollback. Switching back leaves history written during the trial intact.

### View, stop and edit settings

Settings have two tabs: **General** contains window visibility, Windows startup, language and retry behavior; **Monitoring profiles** contains the PowerShell/Python runtime paths, profile paths, editing controls and configuration checks. Existing sessions and first-run profile import open the profiles tab; otherwise General opens.

**Start with Windows** and **Language** are synchronized with the tray and take effect immediately, without stopping monitoring. The startup checkbox reflects shortcut registration and shows a warning when Task Manager has disabled it. Changing the checkbox never overrides that disable. Cancel does not undo these two immediate actions; other options remain drafts until saved.

Settings use a consistent 11-point base font, larger profile rows and DPI-aware label widths. Long content scrolls inside the page while action buttons remain available. When sessions exist, profile paths are read-only but retain normal contrast and can be copied; global startup-display and retry options remain editable.

Select **Stop monitoring and edit** to pause automatic retries, send real Ctrl+C to running monitors, wait for cleanup and close their dedicated PowerShell sessions normally. The same settings window then unlocks. It is not necessary to type `exit` yourself. Monitoring start actions are disabled while editing. Opening Settings again brings the existing window forward.

If a session is busy, has unsubmitted input or does not stop before the timeout (30 seconds by default), the app keeps the page locked, identifies the remaining sessions and restores their consoles. Finish or clear the command and use **Retry entering edit mode**. Other PowerShell commands are not interrupted and no process is forcibly terminated.

| Action after stopping to edit | Result |
| --- | --- |
| Save and resume monitoring | Save, then start only profiles that were running or starting before the stop and are still present and valid. Previously stopped profiles stay stopped. |
| Save only | Save and leave monitoring stopped. |
| Cancel or close | Discard the draft and leave stopped monitoring stopped. Sessions already stopped or closed are not automatically recreated. |

The per-profile automatic-start checkbox controls monitoring when the application launches; Windows sign-in startup is a separate shared setting in General and the tray. Changing the launch-display setting does not immediately show or hide existing windows. Sessions resumed after editing preserve their previous visible or hidden state.

This page registers existing configuration paths. Monitoring features and notification options are edited in the upstream `.conf`; credentials remain in `.env`. Adding another account normally means preparing a separate upstream configuration, then adding it here. Existing paths usually require no changes unless files move or Python/steam_monitor is reinstalled. The app does not rewrite these files.

### Missing files and configuration checks

The page identifies a missing working folder, `.conf`, explicitly selected `.env` or monitor executable beside the relevant field, and marks the profile list. An empty `.env` field is allowed when using environment variables. Missing PowerShell and Python executables are reported separately. **Check configurations** checks all profiles for missing files, static configuration errors and conflicting output paths in the background, then reports passed and failed counts with per-profile details. The explanation is shown beside the action. Checks do not start monitoring, execute the `.conf` or send Steam/Discord requests or notifications.

Missing profiles remain registered for repair. Existing broken profiles do not prevent saving unrelated global options or starting other valid profiles. New or changed profile paths must pass validation before saving. Profiles that share outputs cannot both be selected for automatic monitoring; manual-only alternates are allowed.

Paths are checked again before a tray start. Lightweight existence checks during operation provide warnings without automatically stopping an existing session or replacing paths. A monitor may continue after a file disappears, depending on when the upstream program next accesses it; a running-process indicator is not a guarantee that file output or network requests are succeeding. After repairing paths, use **Check configurations** and start monitoring again when appropriate.

### Manual start, windows and profile order (v1.4.0)

The automatic-monitoring checkbox controls only startup when SteamMonitorTray opens. Unchecked profiles can still be started manually, opened in PowerShell, and included in **Start all**. Automatic retries apply only to monitoring that was actually started. **Save and resume monitoring** restores previously running profiles regardless of their automatic-start checkbox.

Settings selected from the native tray menu are explicitly brought forward; hidden or minimized settings windows are restored, including when Windows starts the GUI process hidden. Use `SteamMonitorTray.exe --settings` to open Settings directly when starting the application. Dedicated shells discard only known automation-injected monochrome defaults, while preserving Windows user/machine color preferences and the monitor’s own color setting.

Select a profile and use **Open PowerShell window** to restore its existing window or create an idle PowerShell prompt without starting monitoring. If there are draft changes, choose **Save and open** or cancel. The settings window remains open and returns to view mode. You can type `steam_monitor` in that dedicated prompt; normal status synchronization and Ctrl+C still work. Double-clicking the tray icon restores all existing independent windows; this version does not use terminal tabs.

Use **↑ / ↓** or drag a profile to reorder it while editing. The insertion line shows where it will land; pause near the top or bottom edge to scroll a longer list. Release outside the list or press Esc to cancel dragging. The selected profile and draft fields are preserved; save to persist the order used by the list, tray menu and batch operations.

Alternate versions may reference the same configuration and history files if only one is selected for automatic monitoring. **Check configurations** identifies shared output as a warning. Each dedicated PowerShell reserves its output paths until it exits. Starting or opening an alternate profile automatically closes a conflicting idle PowerShell and waits for its exit. Running monitors, other commands and unsubmitted input are never forcibly closed; busy or timed-out switches leave the new profile stopped and preserve the old session. **Start all** follows the saved profile order: it chooses the first valid profile for shared output files, skips later conflicting profiles, and starts independent profiles too. Invalid profiles are skipped without reserving their output paths. Reorder profiles to change this priority. A conflicting monitor that is already running is never interrupted automatically. This protects sessions managed by this tray app; it does not control monitor commands launched independently outside it.

Settings format 2 stores `AutoStart` instead of treating `Enabled` as a manual-start permission. Existing choices, identities and order migrate automatically, with the original file preserved as `settings.json.v1.bak` before the first write. To roll back the tray executable, also restore its matching old settings backup. A separately installed monitor can instead be switched without downgrading the tray. Back up private files outside the repository, and never run alternate versions against the same outputs simultaneously.

## Native tray menu and display scaling

Version 1.2.0 uses Windows-native popup menus, following the same Win32 approach as AKKO Link Monitor, with Per-Monitor V2 DPI awareness. Windows draws the menu font, spacing, checkmarks and disabled states. The tray icon keeps its colored status indicators; menu status is shown as text using system colors. The former menu hover hints are replaced by startup status text and operation notices.

Each opening gets a fresh snapshot, including the current Task Manager startup approval. Background monitoring updates do not rebuild an open menu or its submenus. Existing commands, profile names and six interface languages are preserved, including Arabic right-to-left layout.

High DPI features require a Windows version supporting Per-Monitor V2 (Windows 10 version 1703 or later, including Windows 11). See [verification notes](https://github.com/Jazzwind/SteamMonitorTray/blob/main/docs/VERIFICATION.md) for tested environments and outstanding manual checks.

## Tray and PowerShell windows

- Double-click the tray icon to restore existing windows.
- Start or stop profiles together, or control each profile separately.
- Minimize a console to hide it in the tray. Its output and monitoring session are preserved.
- Hiding or minimizing a console releases any active text selection so Quick Edit cannot pause a hidden session. Visible windows still support selecting and copying text; tray commands also release a selection before proceeding.
- **Quit** automatically requests graceful shutdown of every monitor and then exits PowerShell. You do not need to press Ctrl+C manually before quitting.
- The console close button is disabled during monitoring to prevent Windows from closing the entire console directly.
- If shutdown takes more than 30 seconds, the app waits and offers another stop request. It never automatically force-kills a monitor.
- While quitting, the tray shows **Quitting…**. If exit remains incomplete after 30 seconds, the console is restored for inspection and the tray stays available. Finish or clear any pending command and try **Quit** again.

After monitoring stops, the real PowerShell prompt remains available. Enter ordinary commands or type `steam_monitor` to start again. Keyboard Ctrl+C also stops the monitor normally. The wrapper function is limited to app-owned sessions; your PowerShell profile is not changed.

Tray start requests preserve unsubmitted input and reject a busy prompt. The console uses Windows Console Host rather than a Windows Terminal tab. Launching the monitor by a full executable path or creating your own background jobs bypasses tray tracking; use the tray or the `steam_monitor` function for managed monitoring.

## Hide window on startup

The tray menu and settings window share these options:

| Option | Manual launch | Windows startup |
| --- | --- | --- |
| Never hide | Show window | Show window |
| Only when starting with Windows (default) | Show window | Tray only |
| Hide on every launch | Tray only | Tray only |

Both entry points start profiles selected for automatic monitoring. Hidden sessions continue monitoring. This setting affects the next launch; windows can still be shown or hidden later. Hidden consoles are created hidden, rather than briefly displayed and then hidden.

## Language

The **Language** submenu follows **Hide window on startup**; the same selector is available in **Settings → General**. Its default is **Automatic (system language)**. Available languages are 简体中文, English, Français, Русский, Español and العربية: the [six official UN languages](https://www.un.org/our-work/official-languages).

Automatic selection follows the ordered Windows UI language preferences, not regional number/date formatting. Chinese variants use Simplified Chinese; unsupported language lists fall back to English. Manual selection is saved locally and immediately updates tray controls and open settings windows. Arabic uses right-to-left layout while paths remain left-to-right.

User-provided profile names and paths remain unchanged. Upstream monitoring output and Windows file dialogs retain their own language behavior. A new app-owned PowerShell session uses the selected language for the companion’s introductory banner.

## Windows startup

Check **Start with Windows** to create the current user’s `SteamMonitorTray.lnk` startup shortcut. Uncheck it to remove that shortcut. It launches the EXE directly with `--startup`; no batch or PowerShell launcher is used.

| Menu state | Meaning |
| --- | --- |
| Unchecked, not registered | Click to register Windows startup. |
| Checked | Registered; no Task Manager disable detected. |
| Checked, disabled in Task Manager | Registered, but blocked by Windows. Enable it manually in Task Manager → Startup apps. |
| Checked, state unknown/unavailable | Registered, but Windows approval cannot be confirmed. Check Task Manager. |

The checkmark records registration, not permission to override Task Manager. Re-registering never clears a Task Manager disable. Each menu opening reads current state. Unknown `StartupApproved` formats are reported as unknown instead of guessed. Move the app by unchecking and checking startup again to refresh its path.

Windows startup here means after the current user signs in, not a service running before sign-in. `install.ps1` also registers startup; `uninstall.ps1` removes only this app’s shortcut and preserves local settings, profiles and monitoring history.

Select **Open local settings folder** in the tray to inspect your local settings and backups.

## Multiple profiles and recovery

Use a separate saved monitor config for each account. Profiles monitoring different accounts may share a secrets file, but must use distinct log, CSV, state and enabled game-library snapshot files. Alternate-version profiles for the same account may share outputs under the session reservation rules above. Static Python AST inspection checks output collisions without executing the config for inspection. Save numeric Steam64 targets for straightforward path detection; vanity targets require explicit output settings as described in the Chinese guide.

Profile paths are locked while PowerShell sessions exist. Use **Stop monitoring and edit** to close them normally and unlock the same settings window. General preferences remain available.

Unexpected nonzero exits retry after 5, 15 and 30 seconds, then stop. Ten minutes of stable operation resets the retry budget. A manual stop, keyboard Ctrl+C, normal zero exit or Quit cancels retries. Upstream-managed network recovery does not create duplicate processes. “Monitor process running” does not certify Steam API or notification delivery health.

## Local data and privacy

Settings are stored at `%LOCALAPPDATA%\SteamMonitorTray\settings.json`, independently of the repository. Session descriptors are in its private `sessions` subfolder and are removed on normal exit. Named pipes are restricted to the current user and authenticate each session.

The same folder holds update preferences and recovery state in `engine-updates.json`, a pre-switch settings backup in `settings.before-update.json` and managed installations under `engines`. Keep these files private. Leave any environment referenced by an active profile or a rollback entry in place.

The size-limited `launcher.log` records random profile identifiers, states and error types. It does not capture monitor output, credentials or targets. Keep `.env`, real `.conf` files, logs, CSV, state JSON and sensitive screenshots outside Git. Language resources are embedded in the application and require no translation service or network access.

## Tests and releases

Run native integration tests from an ordinary interactive Windows desktop, not a console/pipe-restricted sandbox:

```powershell
.\build.ps1 -Test -OutputDirectory .\artifacts\native-menu\bin
python -m unittest discover -s tests -p 'test_*.py'
python .\scripts\ScanPrivacy.py
.\package.ps1
```

Tests use local fake monitors and isolated configuration/startup metadata. They do not call Steam or Discord. After building with `-BuildTests`, use `.\SteamMonitorTray.Tests.exe --update-tests` in the output folder for offline C# checks. On an interactive Windows desktop, `.\SteamMonitorTray.Tests.exe --update-live-tests` exercises the version switch with real PowerShell sessions and simulated releases.

Packaging writes the portable ZIP and a matching `.zip.sha256` file to `dist`. Compare the first field in that file with `(Get-FileHash .\SteamMonitorTray-1.5.1-portable.zip -Algorithm SHA256).Hash` in the download folder. The ZIP uses a strict runtime allowlist and includes both language guides. Privacy scanning covers source, staged files, reachable Git history and release archives.

Font regression tests also start a fresh process in the real tray initialization order and inspect the native fonts used by text boxes, lists and drop-downs. Checking managed font properties or bitmap previews alone can miss startup DPI errors.

Resize regressions check native header row spacing, fixed footer bounds and pause/resume of background path checks during an interactive resize loop. A local timing probe reports repeated width-change costs; those timings are not a guarantee of drag frame rates on every system.

Packaging builds into its own staging directory, so it does not overwrite a running copy in `bin`. A test-only interactive preview is available after building tests: `artifacts\native-menu\bin\SteamMonitorTray.Tests.exe --preview`. Its profile does not start automatically and startup registration is isolated; the preview closes automatically after three minutes.

Real sign-out/sign-in startup behavior should also be checked manually. Tests never sign you out or restart your computer.

The repository homepage displays English first and expands it by default. Select **简体中文** at the top to read Chinese on the same page; select **English** to return. The code listing stays on the repository homepage. This uses native exclusive disclosure sections in modern browsers. Reloading does not preserve the selected language. If the Chinese link does not respond after a reload, click the prominent **简体中文 · 点击展开中文说明** heading directly; the entire heading is clickable. Language headings can also be clicked to expand or collapse each guide manually.

For documentation updates, edit this file as the English source, then run `python scripts\SyncReadmeEnglish.py` to update the homepage's English section. The script changes only the Chinese navigation link to an in-page target; all other English content stays identical. This standalone file is also included in the portable package; the homepage offers only in-page language links.

## License and supporting upstream

SteamMonitorTray’s independently written companion code is MIT licensed; see [LICENSE](LICENSE). The separately installed upstream project has its own [GPL-3.0 license](https://github.com/misiektoja/steam_monitor/blob/main/LICENSE).

Please consider starring [steam_monitor](https://github.com/misiektoja/steam_monitor). Its maintainer also provides [GitHub Sponsors](https://github.com/sponsors/misiektoja) and [Buy Me a Coffee](https://buymeacoffee.com/misiektoja) links. For public conversation, use the upstream [Discussions](https://github.com/misiektoja/steam_monitor/discussions) rather than opening a bug report just to say thanks.
<!-- ENGLISH_GUIDE_END -->

</details>

<details name="readme-language">
<summary><h2>简体中文 · 点击展开中文说明</h2></summary>

<a name="chinese"></a>
<div align="center">
  <h1>SteamMonitorTray</h1>
  <h3><a href="#user-content-english">English</a> · <strong>简体中文</strong></h3>
  <p><strong>基于 <a href="https://github.com/misiektoja/steam_monitor">misiektoja/steam_monitor</a> 的 Windows 托盘管理器</strong></p>
  <p>原生 PowerShell · 多账号配置 · 引擎更新与回退 · 开机自启动 · 六种界面语言</p>
</div>

为 [steam_monitor](https://github.com/misiektoja/steam_monitor) 提供 Windows 托盘、原生 PowerShell 窗口、多配置管理和登录自启动。

每份配置拥有独立的 PowerShell 会话。收进托盘后监测继续，恢复窗口仍是原来的输出现场。停止使用真正的 Ctrl+C，停止后回到 PowerShell 提示符。

点击 **“退出”** 会自动正常停止监测并退出，无需先手动按 Ctrl+C。

## 上游项目与致谢

本项目的核心监测能力来自 **[steam_monitor](https://github.com/misiektoja/steam_monitor)**，由 **[misiektoja](https://github.com/misiektoja)** 创建并维护。Steam 活动识别、通知发送和监测历史等能力由上游提供。感谢 misiektoja 及贡献者的开发、维护和文档工作。

SteamMonitorTray 在此基础上提供 Windows 托盘控制、会话管理、自启动和多语言界面，通过已安装的命令调用上游程序。监测配置和故障排查请参阅 [上游官方文档](https://misiektoja.github.io/steam_monitor/)。欢迎为 [上游仓库](https://github.com/misiektoja/steam_monitor) 点 Star；作者也提供了 [GitHub Sponsors](https://github.com/sponsors/misiektoja) 和 [Buy Me a Coffee](https://buymeacoffee.com/misiektoja) 支持渠道。

## 环境要求

- Windows 10 / 11，.NET Framework 4.8。
- Windows PowerShell 5.1 与 PSReadLine 2.0 或以上。
- 已安装 Python 和 `steam_monitor`。使用可选的引擎更新功能需要 Python 3.9 或以上版本，并且可以使用 `venv` 和 `pip`。
- 为每个账号准备一份保存了默认目标的 `steam_monitor.conf`，凭据放在对应 `.env` 中。

托盘调用单独安装的上游程序。从 v1.5.0 起，可在托盘中检查并切换到 [PyPI 上的正式版](https://pypi.org/project/steam-monitor/)，每份配置默认手动检查。上游代码遵循 GPL-3.0 许可，托盘程序采用 MIT 许可。本项目由社区独立开发，与 Valve 无隶属关系。

## 快速开始

### 从源码构建

在项目目录打开 PowerShell：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

使用系统自带的 .NET Framework C# 编译器，无需安装 .NET SDK 或下载 NuGet 依赖。程序位于 `bin\SteamMonitorTray.exe`。

覆盖原位置的 EXE 前，请从托盘正常退出旧版。也可以在旧版继续监测时独立构建：`powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -OutputDirectory .\artifacts\preview\bin`。

升级托盘时，请从托盘正常退出旧版，将便携包完整解压到原程序目录。保留同目录下的 `SteamMonitorTray.Monitor.exe`、`SteamMonitorTray.exe.config` 和两个 Python 辅助脚本。启动时仍打开 `SteamMonitorTray.exe`。原有设置、启动项和监测数据继续保留在原位置。

### 选择已有配置

双击程序，首次启动时打开设置。如果左侧列表为空，先点击 **“添加已有配置…”**，选择你原来保存 `steam_monitor.conf` 的文件夹，不是托盘程序源码或 EXE 所在的文件夹。程序会自动填写配置、同目录的 `.env` 和已安装的 `steam_monitor.exe`。

选择左侧刚添加的配置，按下表核对。顶部 PowerShell 和 Python 如果已识别正确，通常无需修改。

| 设置项 | 含义和填写方式 |
| --- | --- |
| 配置名称 | 托盘中显示的名称，例如“主要账号”。随便命名，不用填写 SteamID。 |
| 工作目录 | 监测运行时使用的文件夹。通常是原来保存 `steam_monitor.conf` 的目录。 |
| 配置文件（.conf） | 选择原有 `steam_monitor.conf`，其中保存默认监测目标、通知开关等设置。 |
| 密钥文件（.env） | 通常选择同目录的 `.env`，其中保存 Steam API key、Discord webhook 等密钥。已有这个文件时请选中它；只有已另行设置环境变量时才留空。 |
| 监测程序（exe） | 已安装的 `steam_monitor.exe`。不要选 `SteamMonitorTray.exe`、PowerShell 或 Python。通常会自动找到。 |
| 打开托盘程序后，自动开始监测此账号 | 建议勾选。表示每次打开托盘程序时自动监测这份配置；登录 Windows 时是否打开程序，由自启动项另行控制。 |

核对后点击 **保存**。首次配置保存后会启动已勾选的监测；以后打开程序也会自动启动这些配置。已有配置时，从左侧选中后即可查看，不需要重复添加。

如果没有自动找到监测程序，在 PowerShell 中执行 `Get-Command steam_monitor | Select-Object -ExpandProperty Path`，把显示的完整程序路径填入“监测程序（exe）”。API key、webhook 和 SteamID 不需要直接填写在这个设置窗口中。

也可以在程序尚未运行时导入目录并注册自启动：

```powershell
.\install.ps1 -ProfileDirectory 'D:\SteamProfiles\Primary'
```

已有目录中的 `.env`、配置和历史不会被复制到仓库。上述路径只是示例；不要把真实配置或凭据粘贴进项目源码。

只导入配置，暂时不注册自启动：

```powershell
.\install.ps1 -ProfileDirectory 'D:\SteamProfiles\Primary' -NoStartup
```

从便携发布包使用时，程序就在解压目录，直接运行 `SteamMonitorTray.exe`；无需构建。

## 与 LG TV Companion 一起使用

**“监测程序”继续选择原来的 `Scripts\steam_monitor.exe`。** 从 v1.5.1 起，在兼容的 64 位 CPython 环境中，打开“任务管理器 → 详细信息”即可看到实际运行监测的 **`SteamMonitorTray.Monitor.exe`**。托盘读取已核验的 pip 启动器内的 ZIP 入口，因此命令行中仍可能显示原启动器路径。这样可避开 [LG TV Companion 5.7.0 的进程名匹配](https://github.com/JPersson77/LGTVCompanion/blob/v5.7.0/LGTV%20Companion%20User/Daemon.cpp#L1291-L1360)，无需改动串流设置或重命名启动器。

引擎内的 `sys.executable` 仍指向所选环境的 `python.exe`。检查配置、核验启动器和更新时可能短暂出现 Python 进程。如果启动器通过核验，但 Python 运行环境与专用进程不兼容，托盘会提示进入兼容模式，改用 `python.exe` 读取同一 ZIP 入口。两种方式都不会启动名为 `steam_monitor.exe` 的进程。

自动启动、重试、升级试运行、回退和专用 PowerShell 中的 `steam_monitor` 命令都走这条路径，包括 `--version`。选中同名启动器时，在专用窗口直接输入不带路径的 `steam_monitor.exe` 也会走托盘命令。**在托盘外运行原版 EXE 或在窗口中显式指定 EXE 路径，仍可能触发误判。**

支持可核验的标准 pip 虚拟环境和系统安装。用户级安装还要求托盘配置的基础 Python 与标准用户包目录匹配。隔离启动忽略 `PYTHONPATH`，不运行用户包目录里的启动钩子。无法验证的同名 EXE 会被拦下，控制台会提示选择受支持的 pip 安装。其他文件名的自定义程序仍按原方式直接运行。兼容范围、测试和回退步骤见源码仓库中的 `docs/LG_COMPANION.md`。

## 更新或回退监控引擎

从托盘菜单打开 **“监控引擎更新…”**，选中一份配置，点击 **“检查更新”** 即可对比当前版本与 `steam-monitor` 的最新正式版。**“更新模式”** 对选中的配置立即生效。升级 SteamMonitorTray 本身仍需下载托盘便携包。

| 更新模式 | 托盘运行期间的行为 |
| --- | --- |
| 手动检查（默认） | 由你决定何时检查和安装。 |
| 每天检查，有新版时提醒 | 每天检查一次，由你决定是否安装。 |
| 每天检查并自动更新 | 有新版时可自动切换正在监测的配置。已停止的配置保持停止。 |

**更新前**，请先从托盘启动这份配置。**“立即更新”** 和自动安装都要求监测正在运行。更新器会对照 PyPI 官方 wheel 安装包核验当前程序，跳过 Git 版本、自定义构建和无法核验的安装。使用兼容 pip 入口的本地构建仍可启动。

更新器会访问 `pypi.org` 和 `files.pythonhosted.org`，校验安装包的 SHA-256，在独立的 Python 虚拟环境中准备新版。它从当前安装复制受支持的运行依赖，检查新版能否兼容原配置、输出路径、已有的 CSV 表头和游戏库快照。如果新版要求增加或升级依赖，可能需要手动另行安装。准备失败时，原有监测会继续运行。

**切换时**，监测会短暂停顿。托盘备份设置，正常关闭所选会话，随后使用原工作目录、`.conf`、`.env` 和历史文件路径启动新程序。用于检查配置的 Python 路径保持不变。如果 PowerShell 正忙导致切换暂停，请在对应窗口中完成或清空待处理的命令。若仍处于暂停状态，可在该专用窗口回到空闲提示符后输入 `exit`。

**新版会试运行 120 秒**，期间照常记录事件、发送通知。试运行要求进程持续运行。若已启用游戏库监测，快照也需要在这段时间内刷新。这些检查无法确认通知是否送达。

**需要恢复时**，选中正在监测的配置，核对 **“可回退版本”** 后点击 **“回退”**。如果新版启动或试运行失败，托盘会尝试自动恢复原程序。托盘意外退出时，下次打开会处理未完成的切换。自动更新会跳过试运行失败或已回退的版本，仍可手动重试。请保留上一版安装目录。回退会保留试运行期间新增的历史记录。

## 设置页查看与编辑

设置页分为两个页签：**“常规”** 放置窗口显示方式、开机自启动、语言和重试；**“监测配置”** 放置 PowerShell / Python 运行环境路径、账号路径、编辑操作和配置检查。已有会话或首次添加配置时默认进入“监测配置”，其他情况进入“常规”。

**开机自启动和语言与托盘双向同步，即时生效，无需停止监测。** 自启动勾选反映快捷方式是否注册；被任务管理器禁用时，会显示提醒，程序不会绕过禁用。取消不会撤销这两个即时操作，其余选项仍需保存才生效，页面中有明确说明。

设置页统一使用 11pt 基础字号，加大配置列表行高，并按 DPI 和所选语言调整标签宽度。内容较长时在页面内部滚动，底部操作按钮保持可用。存在会话时，账号路径为只读，但保持正常文字颜色，可以选择、复制；全局显示方式和重试选项仍可修改。

点击 **“停止监测并编辑”**，程序会暂停自动重试，向正在监测的实例发送真正的 Ctrl+C，等待清理完成，再正常关闭它们的专用 PowerShell 会话，随后在当前页面解锁编辑。无需自己输入 `exit`。编辑期间禁用启动监测，再次打开设置会还原已有设置窗口。

如果会话正在执行其他命令、有未提交输入，或超过停止超时（默认 30 秒），页面继续锁定，并列出未关闭的会话、显示对应控制台。完成或清空命令后，点击 **“重试进入编辑模式”**。程序不会中断其他 PowerShell 命令，也不会强制结束进程。

| 停止并编辑后的操作 | 结果 |
| --- | --- |
| 保存并恢复监测 | 保存后，只恢复进入编辑前正在运行或启动中，且仍保留并校验通过的配置；此前已停止的配置保持停止。 |
| 仅保存 | 保存设置，监测保持停止。 |
| 取消或关闭 | 放弃本次修改，已停止的监测保持停止；已经关闭的会话不会自动重建。 |

每份配置中的自动监测勾选决定打开托盘程序时是否开始监测；Windows 登录自启动是“常规”页签与托盘共用的另一项设置。修改“启动时隐藏窗口”不会立即显示或隐藏已有窗口；编辑后恢复会话会保留它原先显示或隐藏的状态。

这个页面登记已有配置的路径。监测项目、通知开关仍在上游 `.conf` 中修改，密钥仍保存在 `.env` 中。新增账号时，通常先准备另一份上游配置，再添加到这里。已有路径通常无需修改，除非移动了文件或重新安装 Python、steam_monitor；托盘不会改写这些原文件。

### 手动启动、窗口与配置顺序（v1.4.0）

“打开托盘程序后，自动开始监测此账号”只控制托盘打开时的自动监测。不勾选也能手动启动、打开 PowerShell，并参与“全部启动”。自动重试只作用于实际启动过的监测。“保存并恢复监测”恢复此前正在运行的配置，不受自动监测勾选影响。

从原生托盘菜单打开设置时会明确将窗口置前，已有隐藏或最小化设置窗口会恢复；即使 Windows 将 GUI 进程以隐藏方式启动，也会恢复原生窗口。启动程序时可使用 `SteamMonitorTray.exe --settings` 直接打开设置。专用 PowerShell 只清理已知工具注入的黑白输出环境，仍尊重 Windows 用户／系统颜色偏好和监测程序自己的配色设置。

选中配置后，点击 **“打开 PowerShell 窗口”**：已有窗口直接还原；没有会话则创建空闲提示符，不启动监测。有未保存修改时可选择“保存并打开”或取消；设置窗口保留，并返回查看模式。在专用提示符输入 `steam_monitor` 仍会同步状态，Ctrl+C 正常停止。双击托盘还原所有已存在的独立窗口；本版没有终端标签页。

编辑时可以使用 **↑ / ↓** 或拖动调整配置顺序。插入线表示放置位置；列表较长时，将鼠标停在上下边缘可滚动查找位置。在列表外松开鼠标或按 Esc 可取消拖动。保留当前选中项与字段草稿；保存后，列表、托盘菜单和批量操作都使用这一顺序。

不同版本的备用配置可以共用原配置和历史文件，但只能勾选其中一份自动监测。“检查配置”将这种情况显示为共用输出提醒。专用 PowerShell 直到退出才释放输出路径。启动或打开另一版本时，会自动正常关闭冲突的空闲 PowerShell，等待退出后继续；无需退出整个托盘。正在运行的监测、其他命令和未提交输入不会被强行关闭；忙碌或超时会取消切换，保留原会话。“全部启动”遵循保存的配置顺序：共用输出时优先启动靠前且通过检查的配置，跳过后续冲突配置，其余独立配置照常启动。无效配置会被跳过，不占用输出优先权；调整排序即可改变优先级。不会自动打断已经运行的冲突监测。此互斥保护覆盖托盘管理的会话，不能拦截用户在外部终端独立启动的监测。

设置格式 2 使用 `AutoStart`，不再将 `Enabled` 当作手动启动权限。原勾选、配置标识及顺序自动迁移，首次写入前保留 `settings.json.v1.bak`。回退托盘 EXE 时也要恢复配套旧设置；仅切换监测程序则无需回退托盘。私人文件应在仓库以外备份，备用版本不能同时写入相同输出。

## 文件缺失与检查配置

工作目录、`.conf`、明确指定的 `.env` 或监测程序缺失时，会在对应字段旁显示具体错误，并标记左侧配置。使用环境变量时，`.env` 路径可以留空。PowerShell、Python 程序缺失会单独提示。**“检查配置”** 在后台检查所有配置的文件存在性、静态配置格式和输出文件冲突，汇总通过与需处理数量，并显示每份配置的具体问题；按钮旁附有检查范围说明。检查不会启动监测、执行 `.conf` 中的代码，也不会访问 Steam、Discord 或发送通知。

原有失效配置保留以供修复，不妨碍保存无关的全局选项，也不阻止其他有效配置启动。新增或改动的配置路径必须在保存前通过检查；共用输出的备用配置允许保留，但不能同时自动监测或打开会话。

从托盘启动前会重新检查路径；运行期间的轻量存在性检查只提示问题，不会自动停止已有会话或替换路径。文件在运行中消失后，原监测进程是否继续正常工作，取决于上游何时再次访问它；“进程运行”不代表日志写入和网络请求一定成功。修复路径后可点击“检查配置”，再按需要启动监测。

## 原生托盘菜单与显示缩放

1.2.0 使用 Windows 原生弹出菜单，参考 AKKO Link Monitor 的 Win32 菜单机制，并启用 Per-Monitor V2 DPI 感知。菜单字体、间距、勾选和禁用状态由 Windows 绘制。托盘图标继续用颜色表示状态，菜单状态使用系统颜色和文字；原来的菜单悬停说明改由自启动状态文字及操作提示承载。

每次打开菜单时生成最新快照，包括任务管理器中的启动批准状态。菜单及子菜单展开期间，后台监测更新不会重建它们。现有功能、配置别名与六种语言均保留，包括阿拉伯语从右向左布局。

高 DPI 功能需要支持 Per-Monitor V2 的 Windows（Windows 10 1703 或更新版本，包括 Windows 11）。已验证环境和仍需人工确认的项目见[验证记录](https://github.com/Jazzwind/SteamMonitorTray/blob/main/docs/VERIFICATION.md)。

## 托盘和窗口

- 双击托盘图标：显示已有窗口。
- 每份配置提供显示、隐藏、启动、停止、打开日志文件夹。
- 顶部提供全部启动、全部停止；配置名称由用户自己命名。
- 最小化控制台会收进托盘。监测期间禁用右上角关闭按钮，避免 Windows 直接关闭整个控制台。
- 隐藏或最小化控制台时会取消文字选择，避免 Quick Edit 暂停隐藏会话。窗口显示时仍可正常选择、复制；托盘命令执行前也会解除选择状态。
- “退出”先向全部监测实例发送 Ctrl+C，待监测退出后再正常退出 PowerShell。
- 如果 30 秒内还没有停止，状态显示“仍在等待停止”；可以继续等或再次发送 Ctrl+C，程序不会自动强杀。
- 退出过程中托盘显示“正在退出…”。超过 30 秒仍未完成时，会还原控制台供检查并保留托盘；完成或清空未结束的命令后可再次选择“退出”。

停止之后可以输入普通 PowerShell 命令，也可以直接输入 `steam_monitor` 再次启动。包装函数只存在于本工具创建的会话里，不改动你的 PowerShell 用户配置。

托盘启动请求通过当前用户专用命名管道和会话内 PSReadLine F24 绑定进入空闲提示符，不使用抢焦点的 SendKeys。已有未提交命令时拒绝插入并提示忙碌，输入保持原样。

手动使用**完整可执行文件路径**绕过 `steam_monitor` 包装函数，或在该终端自行启动后台任务，不属于托盘可管理的监测调用。请通过托盘或直接输入 `steam_monitor` 使用管理功能。交互式设置、帮助、doctor 等一次性命令不作为监测实例计数。

控制台采用 Windows Console Host 的原生窗口，而不是 Windows Terminal 标签页。不会修改系统默认终端。

## 启动时隐藏窗口

托盘菜单和设置界面中的 **“启动时隐藏窗口”** 使用相同的三个选项：

| 选项 | 手动启动 | 开机自启动（登录 Windows 后） |
| --- | --- | --- |
| 不隐藏 | 显示窗口 | 显示窗口 |
| 仅开机自启动时隐藏（默认） | 显示窗口 | 留在托盘 |
| 每次启动时隐藏 | 留在托盘 | 留在托盘 |

两种入口都自动启动已勾选自动监测的配置。“隐藏”表示启动时只显示托盘图标，监测照常运行。修改选项影响下次启动；之后仍可从托盘显示或隐藏窗口。已有设置会保留，只更新界面名称。

程序本体为无控制台的 Windows 可执行文件，会话控制台从创建时就隐藏，需要时才显示。不是先弹出再隐藏。自动化测试会监听窗口显示事件，检查托盘启动时没有初始显示事件；真实登录启动还应按文末清单实机检查。

## 语言

托盘 **“启动时隐藏窗口”** 下方有 **“语言”** 菜单，设置页 **“常规”** 页签也提供同一选项，默认选中 **“自动（跟随系统）”**。提供简体中文、English、Français、Русский、Español、العربية，覆盖联合国目前的 [六种官方语言](https://www.un.org/our-work/official-languages)。

自动选择按照 Windows 的界面语言偏好顺序匹配，不使用地区的数字或日期格式；中文地区变体使用简体中文，没有匹配语言时使用英语。手动选择会保存到本地，并立即更新托盘和已打开的设置窗口。阿拉伯语采用从右向左布局，文件路径仍从左向右显示。

用户填写的配置名称和路径保持原样。原版 steam_monitor 的监测输出、Windows 文件选择对话框有各自的语言行为；新建会话中的本程序引导提示使用所选语言。翻译资源直接内置，不调用在线翻译服务。

GitHub 首页将英文放在最前面并默认展开。点击顶部 **简体中文**，可在当前页面阅读中文；点击 **English** 可以切回，仓库上方的代码列表保持不变。浏览器需支持原生互斥折叠。刷新不会保存所选语言；若刷新后中文链接没有反应，可直接点击放大的 **简体中文 · 点击展开中文说明** 标题展开中文，整行标题均可点击。其他语言标题也可直接点击展开或收起。

## 登录自启动与任务管理器

托盘中有一个可以勾选的 **“开机自启动”** 选项。勾选后，在**当前用户**启动文件夹创建 `SteamMonitorTray.lnk`，直接指向 EXE 并传入 `--startup`；取消勾选则移除这个快捷方式。也可以运行 `install.ps1` 注册。

| 菜单显示 | 含义 |
| --- | --- |
| 未勾选：开机自启动（未注册） | 没有注册启动项，点击即可注册。 |
| 已勾选：开机自启动 | 启动项已注册，未检测到任务管理器禁用。 |
| 已勾选：开机自启动（任务管理器已禁用） | 仍然保留启动项，但 Windows 已禁止它自启动；需要到任务管理器手动启用。 |
| 已勾选：开机自启动（系统状态未知／状态读取失败） | 启动项已注册，但无法可靠确认 Windows 的批准状态，请在任务管理器核对。 |

勾选代表“已经注册、希望自启动”，不能覆盖任务管理器的禁用决定。每次打开托盘菜单都会重新读取实际状态，因此在任务管理器中修改后，无需重启本程序。

从托盘选择 **“打开本地设置目录”**，可查看本地设置和备份。

打开任务管理器 → **启动应用**，找到 **SteamMonitorTray**，即可启用或禁用。也可以按 `Win+R`，输入 `shell:startup` 查看快捷方式。这里的开机启动指登录 Windows 后启动，不是登录前的系统服务。

安装操作和菜单勾选都不修改 Windows 的 `StartupApproved` 禁用记录；你在任务管理器中禁用后，取消再重新勾选也不会擅自重新启用。移动仓库后，可取消再勾选来更新快捷方式路径。

禁用提醒只读检查本程序对应的当前用户 `StartupApproved\StartupFolder` 记录。这是 Windows 兼容性状态，不是稳定的公开 API；遇到无法识别的格式或状态码时显示未知，不猜测为已启用。

移除自启动：

```powershell
.\uninstall.ps1
```

卸载脚本只删除本项目的启动快捷方式，不终止监测，不删除配置、历史或项目目录。请从托盘正常退出。

## 多账号

上游一次调用只监测一个默认目标。为另一个账号准备**另一份配置**，在设置中添加并命名，即可分别或全部启停。不同配置可以引用同一份 `.env`，不必复制凭据。

不同账号配置的日志、CSV、状态文件和启用游戏库检查时的快照必须分开。同一账号的备用版本可按前述会话互斥规则共用输出。启动前会通过 Python AST 静态检查文件路径。不会执行配置来做检查，也不会把检查结果写入包装器日志。

默认目标建议保存为数字 Steam64 ID。使用非数字目标时，需要明确设置 `FILE_SUFFIX` 和 `STEAM_STATUS_FILE`，游戏库快照检查则需要数字目标，避免错误猜测上游解析后的文件名。

设置窗口只管理文件引用，不编辑 API key、webhook 或目标。新增目标仍使用上游 `steam_monitor --setup`；生成的私人文件应保存在仓库以外。

配置会话存在时，配置字段暂不可修改。使用“停止监测并编辑”正常关闭会话后，即可在同一设置窗口编辑；全局选项仍可修改。

## 状态与恢复

状态包括正在启动、监测进程运行、正在停止、已停止、等待重试、异常。**进程运行不代表 Steam API、Discord 或网络始终健康**，具体情况以原程序输出为准。

监测非零异常退出后默认在 5、15、30 秒后各重试一次，三次重试仍失败则停止；持续运行十分钟重置重试预算。手动停止、键盘 Ctrl+C、零退出码正常结束及主动退出会取消重试。上游自身处理的断网不会触发包装器重启。

托盘正常退出时，如果提示符中已有未提交输入，会拒绝覆盖并取消退出；请完成或清空输入后重试。如果正在执行其他 PowerShell 命令，则等待它回到提示符。

## 本地文件与隐私

本地设置：`%LOCALAPPDATA%\SteamMonitorTray\settings.json`。

同一目录下的 `engine-updates.json` 记录更新偏好和恢复状态，`settings.before-update.json` 保存切换前的设置备份，`engines` 存放由托盘管理的独立安装。请勿公开这些文件，也不要删除当前配置或回退记录仍在使用的环境。

本地会话描述：同目录 `sessions` 下的临时文件，正常退出后清理。目录权限限制为当前用户和 SYSTEM。命名管道限制为当前用户，并校验每个会话生成的随机令牌。

本地包装器日志：同目录 `launcher.log`，限制大小，仅记录随机配置标识、状态和错误类型。不会收集原监测输出全文、API key、webhook、SteamID 或配置内容。

以下内容不应进入 GitHub：

- `.env`、真实 `steam_monitor.conf`、本地 `settings.json`。
- 监测日志、CSV、状态 JSON、游戏库快照、设置过程记录。
- 含目标账号、密钥、webhook 或个人目录的截图。

`.gitignore` 已排除运行目录及常见私人文件。发布包使用明确的文件白名单，不会打包整个 `bin` 或运行目录。扫描同时覆盖源文件、暂存区、可达提交历史及发布 ZIP；这不能替代人工审阅。

## 测试和打包

在普通交互式 Windows 会话中运行，不要在限制控制台/命名管道的沙箱内执行集成测试：

```powershell
.\build.ps1 -Test -OutputDirectory .\artifacts\native-menu\bin
python -m unittest discover -s tests -p 'test_*.py'
python .\scripts\ScanPrivacy.py
.\package.ps1
```

测试只运行本地 FakeMonitor，不使用真实配置，不连接 Steam 或 Discord。覆盖隐藏启动、真实 Ctrl+C 清理、实例隔离、输入保留、原生提示符、手动启停同步、输出冲突、管理器重试上限和正常退出。测试产物位于已忽略的 `artifacts` 中。

字体回归会在独立新进程中按真实托盘启动顺序，检查输入框、列表和下拉框实际使用的原生字体。仅检查托管字号属性或位图预览，可能漏掉启动时的 DPI 初始化问题。

缩放回归会检查顶部实际行间距、底部按钮区域，以及交互调整窗口期间后台路径检查的暂停和恢复。另有本地计时探针记录连续改宽度的耗时；这些数据不等同于所有设备上的实际鼠标拖动帧率。

使用 `-BuildTests` 构建后，在输出目录运行 `.\SteamMonitorTray.Tests.exe --update-tests` 可执行 C# 引擎更新离线测试。在可交互的 Windows 桌面运行 `.\SteamMonitorTray.Tests.exe --update-live-tests`，可以使用真实 PowerShell 会话和模拟发行版测试版本切换。

便携 ZIP 和配套的 `.zip.sha256` 文件位于 `dist`。在下载目录运行 `(Get-FileHash .\SteamMonitorTray-1.5.1-portable.zip -Algorithm SHA256).Hash`，将结果与校验文件的第一列对比。Python 和 `steam_monitor` 需单独安装。构建脚本兼容 Windows PowerShell 5.1，复制到发布目录的会话脚本使用 UTF-8 BOM，避免中文乱码。

打包在独立暂存目录构建，不覆盖正在运行的 `bin`。编译测试后，可运行 `artifacts\native-menu\bin\SteamMonitorTray.Tests.exe --preview` 打开本地交互预览。预览配置不自动监测、自启动注册使用隔离位置，三分钟后自动正常关闭。

维护英文文档时，以 `README.en.md` 为英文正文来源，修改后运行 `python scripts\SyncReadmeEnglish.py` 同步首页英文区。同步时仅将“简体中文”链接改为页内切换，其余英文内容保持一致。`README.en.md` 同时作为便携包中的独立英文说明；首页仅提供页内语言切换入口。

## 真实机器验收

- 三种显示模式分别手动测试；托盘模式不能闪黑框或出现任务栏窗口。
- 最小化、显示、隐藏均保持原有输出和监测运行。
- 任务管理器禁用启动项后重新登录不启动，重新启用后按策略启动。
- 登录初期网络不可用时检查原监测输出，不要把“进程运行”当成网络健康。
- 确认原来的日志、CSV 和状态文件继续写入原目录。

自动测试不替代真实注销/登录检查；程序不会为了验证自启动而自动注销或重启你的电脑。

</details>
