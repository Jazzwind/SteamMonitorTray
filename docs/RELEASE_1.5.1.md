<details name="release-language" open>
<summary><strong>English</strong></summary>

## v1.5.1 · A dedicated monitor process

With a compatible 64-bit CPython installation, the monitor now appears as **`SteamMonitorTray.Monitor.exe`** in Task Manager → Details. This avoids [LG TV Companion 5.7.0’s process name match](https://github.com/JPersson77/LGTVCompanion/blob/v5.7.0/LGTV%20Companion%20User/Daemon.cpp#L1291-L1360) for `steam_monitor.exe` without changing streaming settings.

- Keep the original `Scripts\steam_monitor.exe` selected. Your engine, settings, history paths and update preferences stay in place.
- Short-lived `python.exe` processes can appear during checks and updates. If the dedicated host is incompatible, the tray displays a notice and runs the verified ZIP entry in `python.exe`. If launcher verification fails, startup stops.
- Start monitoring through the tray or type `steam_monitor` in its PowerShell window. Directly launching the original EXE can still trigger the match.

**Upgrade** by quitting the old tray normally, extracting the complete **SteamMonitorTray-1.5.1-portable.zip** into the app folder and opening **`SteamMonitorTray.exe`**. The accompanying `.zip.sha256` file contains the archive checksum. See the [compatibility notes](https://github.com/Jazzwind/SteamMonitorTray/blob/main/docs/LG_COMPANION.md) for verification and rollback.

</details>

<details name="release-language">
<summary><h2>简体中文 · 点击展开</h2></summary>

## v1.5.1 · 独立的监测进程

使用兼容的 64 位 CPython 时，可在“任务管理器 → 详细信息”中看到实际执行监测的 **`SteamMonitorTray.Monitor.exe`**。这样能避开 [LG TV Companion 5.7.0 对 `steam_monitor.exe` 的进程名匹配](https://github.com/JPersson77/LGTVCompanion/blob/v5.7.0/LGTV%20Companion%20User/Daemon.cpp#L1291-L1360)，无需改动串流设置。

- “监测程序”继续选择原来的 `Scripts\steam_monitor.exe`。引擎、配置、历史记录路径和更新偏好保持不变。
- 检查和更新时可能短暂出现 `python.exe`。专用进程与运行环境不兼容时，托盘会给出提示，改用 `python.exe` 读取已核验的 ZIP 入口。如果启动器核验失败，则取消启动。
- 请通过托盘启动监测，或在专用 PowerShell 窗口输入 `steam_monitor`。直接运行原 EXE 仍可能触发误判。

**升级方法**　从托盘正常退出旧版，将 **SteamMonitorTray-1.5.1-portable.zip** 完整解压到程序目录，打开 **`SteamMonitorTray.exe`**。配套的 `.zip.sha256` 文件提供压缩包校验值。核对进程与回退步骤见[兼容性说明](https://github.com/Jazzwind/SteamMonitorTray/blob/main/docs/LG_COMPANION.md)。

</details>
