# SteamMonitorTray and LG TV Companion

## Which process should I see?

Keep **`Scripts\steam_monitor.exe`** in the profile. Start the app with **`SteamMonitorTray.exe`**. With a compatible 64-bit CPython installation, Task Manager → Details shows **`SteamMonitorTray.Monitor.exe`** for the running monitor. The dedicated process loads the Python runtime for that installation and calls `Py_Main` in the same process. Python’s `sys.executable` still points to the selected interpreter.

LG TV Companion 5.7.0 [checks the process image name](https://github.com/JPersson77/LGTVCompanion/blob/v5.7.0/LGTV%20Companion%20User/Daemon.cpp#L1291-L1360). The original launcher path can appear in the command line because the tray reads its ZIP entry. Short-lived Python processes may handle verification or updates. When the dedicated host is incompatible with the verified installation, compatibility mode runs the same ZIP entry in `python.exe` and displays a notice. A failed launcher check stops the launch. Both paths avoid starting a process named `steam_monitor.exe`.

Use `steam_monitor` in the tray’s PowerShell window. Launching the EXE by path or outside the tray can still trigger the match. To undo this change, quit the tray and restore the complete previous tray package. The engine rollback control only changes the monitor version.

## 如何识别监测进程

| 任务管理器 → 详细信息 | 用途 |
| --- | --- |
| `SteamMonitorTray.exe` | 托盘程序，双击它启动 |
| `SteamMonitorTray.Session.exe` | 管理专用 PowerShell 会话 |
| `SteamMonitorTray.Monitor.exe` | 兼容的 64 位 CPython 环境中，实际执行监测的工作进程 |
| `python.exe` | 用于启动前核验、配置检查和引擎更新。进入兼容模式时也负责持续运行监测，专用窗口会给出提示 |

## 适用范围

LG TV Companion 5.7.0 的[列表和定时器](https://github.com/JPersson77/LGTVCompanion/blob/v5.7.0/LGTV%20Companion%20User/Daemon.cpp#L60-L124)包含 `steam_monitor.exe`。其[进程扫描](https://github.com/JPersson77/LGTVCompanion/blob/v5.7.0/LGTV%20Companion%20User/Daemon.cpp#L1291-L1360)比较映像文件名，随后将 Steam 与 Sunshine 等来源的[串流状态合并](https://github.com/JPersson77/LGTVCompanion/blob/v5.7.0/LGTV%20Companion%20User/Daemon.cpp#L1416-L1508)。托盘只改变自己启动监测的方式。LG、Steam、Sunshine 和 Moonlight 的配置保持原样。

**继续选择原始的 `Scripts\steam_monitor.exe`。** 命令行中看到该路径是正常的。判断冲突应查看 Windows 进程的映像名。专用 PowerShell 中使用 `steam_monitor` 即可。选中同名启动器时，裸命令 `steam_monitor.exe` 也是该函数的别名，仅在这个窗口中生效。

| 安装方式 | 行为 |
| --- | --- |
| 标准 pip venv | 核对启动器记录及虚拟环境的 `Scripts\python.exe`，使用该环境的包与依赖 |
| 标准系统级 pip | 核对安装根目录的 `python.exe` 和对应的包目录 |
| 标准 pip 用户安装 | 要求启动器指向托盘检查用 Python 对应的基础解释器，且包目录与该解释器的用户目录一致。显式加入该目录后用 `runpy.run_path` 运行同一 ZIP |
| 老版本、Git 构建 | 符合相同单模块布局和已知 pip 入口即可运行。升级仍须独立通过官方 wheel 校验 |
| 同名非 pip 程序、未知入口、无匹配解释器 | 在专用窗口提示兼容性错误并返回非零状态。不会尝试直接执行原 EXE 或从 PATH 另找解释器 |
| 其他文件名的自定义程序 | 保持原有调用方式。若该程序自行产生同名子进程，托盘无法代为规避 |

在托盘外直接运行原 EXE，或在专用窗口使用 `& '完整路径\steam_monitor.exe'`、`.\steam_monitor.exe`、`Start-Process` 等直接启动方式，仍可能触发 LG。已经启动的会话不会自动换用新代码。

## 启动和升级

- 自动启动、托盘操作、重试、版本切换和回退通过 `SessionClient`、`SessionHost`、`SessionBridge` 进入 `Session.ps1`。手动命令和 `--version` 走同一函数。配置文件、环境文件和用户参数分别传递，沿用 Windows PowerShell 原来的原生参数规则。
- 每次以托盘设置中的 Python 离线调用 `EngineUpdate.py _launcher`。验证 pip 安装标记、唯一的安装元数据、RECORD 中的路径、SHA-256 和大小、distlib 启动代码、解释器路径、ZIP 中唯一的已知入口及单文件模块布局。此步骤不联网，不执行监测代码。它用于判断启动方式，不能证明软件的发布者身份。
- 在兼容的 64 位 CPython 环境中，`SteamMonitorTray.Monitor.exe` 在自身进程内加载对应的 Python 运行库并调用 `Py_Main`。引擎看到的 `sys.executable` 仍指向所选安装的 `python.exe`。环境不兼容时，托盘会提示改用该解释器读取同一 ZIP 入口。若启动器校验失败，则停止启动。
- 两种方式都保留 distlib 对 `sys.argv[0]` 的处理。[上游 2.2](https://github.com/misiektoja/steam_monitor/blob/v2.2/steam_monitor.py) 会检查该参数是否以 `.py` 结尾。隔离启动避免从当前工作目录或 `PYTHONPATH` 加载同名模块，也不执行用户级 `.pth`。依赖这些机制的特殊安装可能无法运行。兼容模式下，Windows 虚拟环境有时会同时显示 Python 重定向器和 Python 工作进程，两者只有一个监测写入者。
- `Profile.Executable` 和升级记录继续保存原始 EXE 路径。更新面板的 `current` 只读取元数据。`check` 和 `prepare` 仍须通过官方来源、wheel 内容及候选路径等检查。试运行成功后才保存候选路径，回退时重新核验原入口。托盘不会改写已安装的启动器，也不更改配置或历史文件的格式。

## 在隔离目录复验

在项目根目录使用带 pip 和 venv 的 Windows 基础 Python 3.13 和交互桌面。以下命令在测试进程内设置环境变量，建议在独立 PowerShell 窗口执行。所有测试路径均使用合成数据。测试框架的自启动测试只操作临时快捷方式及专用测试注册表项，并在结束时清理。

```powershell
$base = Join-Path $PWD ("artifacts\lg-" + [guid]::NewGuid().ToString('N').Substring(0,6))
$env:TEMP = $env:TMP = (New-Item -ItemType Directory -Path "$base\temp" -Force).FullName
$env:PYTHONDONTWRITEBYTECODE = '1'
$env:SMT_FIXTURE_PYTHON = (Get-Command python.exe).Source
& $env:SMT_FIXTURE_PYTHON -I -B tests\launcher_fixture.py "$base\sample"
if ($LASTEXITCODE) { throw 'Fixture setup failed' }
$env:SMT_COLOR_TEST_PYTHON = "$base\sample\Scripts\python.exe"
$env:SMT_TEST_EXE = "$base\sample\Scripts\steam_monitor.exe"
$env:SMT_TEST_WHEEL = "$base\sample\steam_monitor-2.2-py3-none-any.whl"
.\build.ps1 -BuildTests -OutputDirectory "$base\check"
$test = "$base\check\SteamMonitorTray.Tests.exe"
& $test --launcher-tests
& $test --update-tests
& $test --update-live-tests
& $test
& $env:SMT_FIXTURE_PYTHON -B -m unittest discover -s tests -p 'test_*.py'
& $env:SMT_FIXTURE_PYTHON -B scripts\SyncReadmeEnglish.py --check
& $env:SMT_FIXTURE_PYTHON -B scripts\ScanPrivacy.py
```

`--launcher-tests` 通过专用 PowerShell 输入命令。合成监测会话连续运行至少 30 秒，期间重复枚举本控制台的 PID，用 `QueryFullProcessImageNameW` 读取映像，并由 C# 检查存活进程的 `MainModule.FileName`。测试还检查工作目录遮蔽、中文路径、参数、Ctrl+C、退出码、重试和托盘退出。`--update-live-tests` 用两个离线 pip venv 完成 9 次启动，模拟发布服务和试运行时钟，实际运行会话交接、失败恢复及停止。Python 测试另用本地合成 wheel 覆盖真实准备流程。控制台清单、采样和调用记录在 `$base\artifacts\tests\<测试编号>\` 下的 `fixture.console`、`fixture.samples`、`fixture.calls` 中。不要在旧版测试程序上运行这些命令，旧升级测试会直接启动同名假 EXE。

## 实机验收，需另行确认

1. 先确认没有真实远程串流。正常停止旧监测，等清理完成后从托盘退出。核对没有残留的 `steam_monitor.exe`。若有，先辨认来源，不要按进程名批量终止。
2. 保留旧托盘的完整目录。用新目录的 `SteamMonitorTray.exe` 启动托盘，注意已开启自动启动的配置可能直接恢复。确认每份输出只有一个写入者，控制台输出和历史记录正常。核对进程映像是否为 `SteamMonitorTray.Monitor.exe`。若窗口明确提示进入兼容模式，核对其映像是否为 `python.exe`。两种情况下都应确认该会话没有产生名为 `steam_monitor.exe` 的进程。
3. 从监测启动起观察至少 30 秒，核对 LG 日志没有新增误报的 Steam 串流连接，电视状态未被意外改变。
4. 另选允许电视状态变化的时段，单独验证真实 Moonlight 连接、断开及预期的 LG 联动。

## 回退托盘修复

正常停止新会话并退出托盘，再使用保留的旧版整套运行文件。不要混用两版 DLL、脚本和 EXE。此修复不改变设置格式。回到旧托盘也会恢复原有的同名进程风险。引擎面板中的“回退”只切换监测版本，不能撤销这项托盘修复。
