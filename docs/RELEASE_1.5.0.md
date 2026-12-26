<details name="release-language" open>
<summary><strong>English</strong></summary>

## v1.5.0 · Monitoring engine updates and rollback

You can now update [steam_monitor](https://github.com/misiektoja/steam_monitor) directly from the Windows tray. **Each profile starts in manual mode.** Installing this tray release alone leaves your current engine in place.

1. Open **Monitoring engine updates…**, select a profile and click **Check for updates**. Compare the installed version with the latest stable release on [PyPI](https://pypi.org/project/steam-monitor/).
2. For a running profile, choose **Update now**. You can also opt into a daily reminder or automatic updates. Automatic updates leave stopped profiles stopped.
3. To return to the previous installation, select the running profile and choose **Roll back**. Keep that installation available.

The updater requires Python 3.9+ with `venv` and `pip`. It checks the official wheel against its SHA-256 digest and prepares a separate virtual environment using existing dependencies. A release that requires new dependencies may need manual installation. The updater skips Git builds, modified installations and versions it cannot verify.

The switch briefly interrupts monitoring. The tray backs up its settings and restarts the profile with the same configuration and history paths. During the two-minute trial, the monitor can log events and send notifications. It must stay running and refresh the games snapshot if library tracking is enabled. If startup or the trial fails, the tray attempts to restore the previous engine. Automatic updates skip failed or rolled-back releases. Rollback preserves history recorded during the trial.

### Install the tray release

Download **SteamMonitorTray-1.5.0-portable.zip** and the matching **.zip.sha256** file. Compare the checksum with `Get-FileHash .\SteamMonitorTray-1.5.0-portable.zip -Algorithm SHA256`. Quit the old tray app normally and extract the complete folder into its original location. Keep `EngineUpdate.py`, `InspectConfig.py` and `SteamMonitorTray.exe.config` next to the EXE. Python and the first monitor installation are separate requirements.

Thanks to [misiektoja](https://github.com/misiektoja) and the upstream contributors for the monitoring engine and documentation.

</details>

<details name="release-language">
<summary><h2>简体中文 · 点击展开</h2></summary>

## v1.5.0 · 监控引擎更新与回退

现在可以直接从 Windows 托盘更新 [steam_monitor](https://github.com/misiektoja/steam_monitor)。**每份配置默认手动检查。** 单独升级托盘会保留正在使用的引擎版本。

1. 打开 **“监控引擎更新…”**，选择一份配置，点击 **“检查更新”**，对比当前版本和 [PyPI 最新正式版](https://pypi.org/project/steam-monitor/)。
2. 监测运行时可选择 **“立即更新”**。也可以开启每日提醒或自动更新。自动更新会让已停止的配置保持停止。
3. 如需恢复，选中正在监测的配置，点击 **“回退”**。请保留上一版的安装目录。

更新功能需要 Python 3.9 或以上版本，并且可以使用 `venv` 和 `pip`。更新器会核验官方 wheel 安装包的 SHA-256，并在独立的虚拟环境中沿用已有依赖。如果新版要求增加或升级依赖，可能需要手动另行安装。更新器会跳过 Git 版本、修改过的安装和无法核验的版本。

切换时监测会短暂停顿。托盘备份设置，使用原来的配置和历史路径重新启动监测。新版试运行两分钟，期间照常记录事件、发送通知。进程需持续运行，已启用游戏库监测的配置还需刷新快照。启动或试运行失败时，托盘会尝试恢复原引擎。自动更新会跳过试运行失败或已回退的版本。回退会保留试运行期间新增的历史记录。

### 安装托盘新版

下载 **SteamMonitorTray-1.5.0-portable.zip** 和配套的 **.zip.sha256** 文件，运行 `Get-FileHash .\SteamMonitorTray-1.5.0-portable.zip -Algorithm SHA256` 核对校验值。从托盘正常退出旧版后，将整套文件解压到原程序目录。请让 `EngineUpdate.py`、`InspectConfig.py`、`SteamMonitorTray.exe.config` 与 EXE 保持在同一目录。初次使用仍需单独安装 Python 和监控引擎。

感谢 [misiektoja](https://github.com/misiektoja) 和上游贡献者提供监控引擎与文档。

</details>
