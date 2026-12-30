# Codex Quota Auto Resume

An unofficial Windows desktop companion for one-shot retries after a Codex usage limit. Click the floating robot in a local conversation to watch its current turn. If the turn hits a recognized quota limit, the robot shows a countdown and asks Codex CLI to continue that thread once. The companion does not buy credits or change quota limits.

**Experimental.** The UI uses simple English. The code depends on private desktop UI and storage formats. A real quota reset followed by a successful CLI continuation has not been verified end to end.

## 中文简介

Codex Quota Auto Resume 是一款非官方 Windows 桌面辅助工具，用于在 Codex 达到使用额度后尝试续跑一次。点击本地会话中的悬浮机器人可监视当前轮次；如果检测到受支持的额度限制，工具会显示倒计时，并请求 Codex CLI 继续该会话一次。它不会购买额度或修改额度限制。

**实验性项目：** 界面使用简洁英文，代码依赖桌面应用的私有 UI 和存储格式。真实额度重置后通过 CLI 成功续跑的完整流程尚未得到端到端验证。安装和使用要求请参阅下方英文说明。

## 한국어 소개

Codex Quota Auto Resume는 Codex 사용 한도에 도달한 뒤 한 번 이어서 실행하도록 돕는 비공식 Windows 데스크톱 도구입니다. 로컬 대화의 떠 있는 로봇을 클릭하면 현재 턴을 감시합니다. 지원되는 한도 제한이 감지되면 카운트다운을 표시하고 Codex CLI에 해당 대화를 한 번 계속하도록 요청합니다. 크레딧을 구매하거나 사용 한도를 변경하지 않습니다.

**실험적 프로젝트:** UI는 간결한 영어로 제공되며, 코드는 데스크톱 앱의 비공개 UI와 저장 형식에 의존합니다. 실제 한도 재설정 후 CLI로 성공적으로 이어 실행하는 전체 과정은 아직 엔드투엔드로 검증되지 않았습니다. 설치 및 사용 요구 사항은 아래 영어 설명을 참조하세요.

## 日本語紹介

Codex Quota Auto Resume は、Codex の使用上限に達した後に一度だけ続行を試みるための非公式 Windows デスクトップ補助ツールです。ローカルの会話で浮かんでいるロボットをクリックすると、現在のターンを監視します。対応する使用上限を検出するとカウントダウンを表示し、Codex CLI にその会話の続きを一度実行するよう依頼します。クレジットの購入や使用上限の変更は行いません。

**実験的なプロジェクト:** UI は簡潔な英語で表示され、コードはデスクトップアプリの非公開 UI と保存形式に依存しています。実際の上限リセット後に CLI で正常に続行する一連の流れは、まだエンドツーエンドで検証されていません。インストールと使用の要件は以下の英語の説明を参照してください。

## Requirements

- A 64-bit Windows desktop with an interactive user session, Task Scheduler, Windows PowerShell 5.1 and its ScheduledTasks module.
- .NET Framework 4.8 with the x64 C# compiler, Windows Forms, System.Drawing, WindowsBase and UI Automation assemblies. The build uses the Framework64 compiler supplied with Windows.
- A compatible packaged Codex desktop app. Detection looks for ChatGPT.exe or Codex.exe in an OpenAI.Codex WindowsApps package. Only local threads with a matching SQLite index and JSONL rollout are supported.
- Python 3.11 or later with sqlite3. No pip packages are needed.
- A trusted native codex.exe that supports the command below, already signed in to the intended account. An npm command shim alone will not work. The CLI and desktop app must see the same local Codex home and workspace. The worker uses CODEX_HOME when set, otherwise the current user's .codex directory. A scheduled task may have a different environment from an interactive terminal.

## Build and test without installing

Run these commands from the repository root in Windows PowerShell. Use an empty, disposable output location. The default build creates a new build directory and refuses to overwrite one that already exists.

```powershell
.\setup.ps1
python.exe -I -B .\tests\test_watch.py -v
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /codepage:65001 /target:exe /out:build\OrbSmoke.exe src\Orb.cs tests\OrbSmoke.cs
.\build\OrbSmoke.exe
```

Use `-BuildDirectory` to choose another new directory. Without `-Install`, setup only compiles the two programs and copies the Python worker. It does not register a task, create runtime path files or start the companion. The build output alone is not a configured installation. The orb smoke test needs a Windows desktop.

## Install on a clean machine

Review the sources and use a normal, non-elevated Windows PowerShell session outside any app-specific filesystem virtualization. Check that script execution is permitted by your system policy. Do not run a second copy alongside an existing companion.

```powershell
$py = (Get-Command python.exe -CommandType Application | Select-Object -First 1).Source
$cli = (Get-Command codex.exe -CommandType Application | Select-Object -First 1).Source
& $py --version
& $cli login status
& $cli exec -s workspace-write resume --help
.\setup.ps1 -Install -PythonExe $py -CodexExe $cli
Get-ScheduledTask -TaskName CodexQuotaAutoResume
```

If discovery returns an alias, a shim or the wrong version, supply absolute paths to trusted executables instead. The installer resolves paths once, verifies Python and CLI help, and builds into `%LOCALAPPDATA%\CodexQuotaAutoResume`. It records those paths locally in `python.path` and `codex.path`. It does not sign you in. The task runs as the current interactive user with limited privileges at logon and starts immediately. Setup refuses an existing target directory, a detected companion process, or a task called CodexQuotaResume or CodexQuotaAutoResume.

## Use

1. Open the desktop app, choose a local conversation with a unique title and start a task. You can also select a task whose latest turn has already stopped at a recognized usage limit.
2. Click the robot or press **F8** with the app in front. Green means the current turn is being watched. An idle or completed turn cannot be armed for a future prompt.
3. Amber shows the estimated time until a retry. The countdown includes a two-minute buffer. A countdown labeled 其他倒计时 belongs to another conversation.
4. Click again or press **F8** to cancel a pending retry. **Shift + F8** checks status without toggling. Drag the robot to reposition it. Clicking from another app first brings Codex forward.
5. Use the tray menu to check the waiting count, clear all pending watches, open the local runtime folder or bring the robot back onscreen. Cancellation cannot stop a CLI process that has already started.

Blue indicates that the selected conversation is unarmed. The orb normally hides when Codex loses focus and no watches are pending. Multiple conversations can be armed independently. Closing the last detected desktop window stops the companion. A lightweight window watcher stays alive while the scheduled task runs. Pending watches are rechecked after reopening. Sleep, sign-out and app closure delay retries. The machine is not woken for a retry.

## How it works

- `src/Link.cs` monitors the desktop window. `src/Tray.cs` uses Windows UI Automation and an exact local title match, registers hotkeys and serializes worker calls. `src/Orb.cs` draws the animated overlay at 1.5× scale.
- `src/watch.py` opens the newest numbered state database in read-only mode. It locates a single unarchived thread, validates the rollout path and reads recent events backwards. It stores a watch for the selected thread and turn. The worker polls roughly every six seconds while watches exist.
- Only a recognized `usage_limit_exceeded` event can trigger a retry. The parser looks for an English local-time reset message, optionally with a date. Its fallback uses a reported Codex quota window at least 99% used with a future reset timestamp. Unknown reset times cannot initiate a retry. Time zones, daylight saving and changed event formats may affect estimates.
- Completion, abort, a changed turn, changed stored account metadata, directory or derived sandbox mode, or a ten-day expiry can disarm the watch. The worker rechecks the last event and consumes the watch before launching the CLI. A crash in that interval can lose a retry. A manual action can still race with dispatch.
- The command is equivalent to `codex.exe exec -s MODE resume --skip-git-repo-check THREAD_ID PROMPT` in the original working directory. The fixed Chinese prompt asks Codex to verify progress, avoid duplicate work, stay within scope and stop if user input is needed. A new turn is evidence of activity only. The worker drops its launch check after about two minutes. It does not capture CLI output, verify completion or retry a failed launch automatically.

## Permissions and privacy

Arming a watch authorizes a later unattended model request that can consume quota and run tools. Use it only in trusted workspaces. The command skips the Git repository check and always supplies either read-only or workspace-write. Workspace-write is used for stored workspace-write or full-access modes and for managed profiles with a matching writable directory. Other profiles fall back to read-only. This mapping cannot reproduce every desktop permission, approval rule, tool or network setting. The worker does not verify the CLI's active account against the desktop login. Clear watches before changing accounts or workspaces.

The companion reads local titles and session files. It has no separate telemetry client. The resumed CLI communicates with its configured services as usual. Runtime files can contain sensitive data, including thread and turn identifiers, account metadata, workspace paths, timestamps and errors. Keep the installation directory private. Never publish its contents, your Codex home, credentials, runtime path files, watch.json, position.txt, events.log or build artifacts. The repository ignore rules allow only the listed source and documentation files.

## Troubleshooting and removal

If the robot is missing, check the task state, the desktop package and the tray menu. For a title mismatch, open the conversation, wait for the title to settle and rename duplicate titles. The toolbar fallback recognizes English and Simplified Chinese. If an update moved Python or the CLI, check the two private path files. Keep each file to one absolute executable path without quotes. If a retry fails, inspect the original conversation and the local events.log before manually continuing. A different CLI session, a locked thread, changed schemas, unavailable approvals or an expired login can all prevent a successful continuation.

To remove this installation, clear pending watches from the tray first. Close the desktop app and wait for the orb to exit. Verify the task action points to this installation before removing it.

```powershell
(Get-ScheduledTask -TaskName CodexQuotaAutoResume).Actions
Stop-ScheduledTask -TaskName CodexQuotaAutoResume
Unregister-ScheduledTask -TaskName CodexQuotaAutoResume -Confirm
```

After inspecting the contents, remove only the private CodexQuotaAutoResume installation folder if it is no longer needed. A partial installation can leave that folder or a registered task behind. Check both before reinstalling. Removing the companion does not cancel an already dispatched CLI run.

## Verification status

The source-only copy compiled on Windows with the .NET Framework compiler and Windows PowerShell 5.1. Twelve offline Python tests passed on Python 3.12 using synthetic events, a disposable SQLite database and mocked process creation. They cover cancellation, status queries, delayed one-shot dispatch, date handling, quota metadata fallback, missing reset times, normal completion, aborts, manual takeover, duplicate titles, changed directories, expiry, missing CLI and failed launches. The standalone Windows Forms smoke test passed for arm, cancel, countdown rendering and drag without toggling.

The original local implementation was also exercised with desktop title detection and click-to-toggle. The generalized installer has not been run in install mode against a live account. A clean-machine installation, reboot, real quota recovery, simultaneous desktop and CLI access, and compatibility across app versions remain unverified.

## License / 版权 / 라이선스 / ライセンス

DocAiHub-owned material is for non-commercial use; copies and derivatives must retain the notice and credit DocAiHub. Commercial use requires prior written permission. See [LICENSE](LICENSE). Third-party components follow their own licenses.

DocAiHub 拥有的部分限非商业用途；副本及衍生作品须保留声明并署名 DocAiHub。商用需事先取得书面许可。详见 [LICENSE](LICENSE)；第三方组件遵循其各自许可。
