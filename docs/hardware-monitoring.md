# Hardware monitoring

Monitoring frames show temperatures, CPU and memory usage, fans, power, and other readings exposed by your hardware. Enable **Monitoring** in **Options → Plugins/Features**, then configure it on its own **Options → Monitoring** page. Existing configured monitors are enabled automatically during the first upgrade. Windows 10/11 is supported; the available sensors depend on the machine, its drivers, and permissions. See [Plugins and features](plugins.md) for loading, disabling and restart behavior.

The configuration has four tabs:

- **Monitors**: add readings, rename them, set update intervals, and enable, disable, or delete collection.
- **Frames**: create, edit, and delete monitoring frames in the current profile. Shared monitors remain available across profiles.
- **Alerts**: manage rules across all shared monitors and configure the Pushbullet account.
- **Advanced**: check sensor access status and enable or stop the elevated helper for this run.

## Add a monitor and a frame

1. Open **Options → Monitoring → Monitors → Add monitor…** and wait for discovery. Choose a hardware category (such as **Processors**, **Graphics**, or **Storage**), then click the named device you want to monitor.
2. Choose what to measure: for example **Temperature**, **Usage**, **Fan speed**, or **Power**. Each choice explains the measurement and shows only that device's supported metrics. Choose a reading on the next page; its units, explanation, and discovery availability appear beside it. Give the monitor a name and choose an update interval of **1–3600 seconds**, or use the 1s/5s/30s/1m presets. Click **Add monitor**.
3. Open **Frames → New frame…** (also available as **New Monitoring Frame** in a frame's heart menu).
4. Name the frame and choose **Cards**, **Horizontal**, or a two-column **Grid** layout. Click **Add display** to add a row, then double-click its cells to select the shared monitor and visualization.
5. Choose **Number**, **Bar**, **Gauge**, or **History**. Set bar/gauge minimum and maximum values in the row. Select a row to **Move up**, **Move down**, or **Remove display**. Click **Save frame** to apply all changes; **Cancel** leaves an existing frame unchanged. Creating a new frame creates an empty frame immediately, which you can edit later or delete from the Frames tab.

One shared monitor owns each distinct reading. Choosing a reading that is already monitored opens the existing monitor. Add as many displays of it as you need, including in other profiles; displays share samples and alerts, while keeping their own visualization and scale. Windows logical-processor readings and hardware-provider physical-core readings can differ, especially on processors with simultaneous multithreading.

The picker starts with overall CPU readings when available. Expand **Show individual cores and logical processors** to see the detailed readings; metrics that only have per-core readings show those directly. In **Network**, normal adapters are shown first, and **Show Windows filter and system interfaces** exposes the internal interfaces. Every discovered reading remains accessible. A reading marked unavailable can still be added, but may need device activity, permissions, or a driver before it produces values. Already-added readings are labeled and use **Edit existing monitor** instead of creating a duplicate. Use **Back** to change the device or metric.

Select a frame in **Frames → Edit frame…**, or right-click it and choose **Configure monitors…**, to use the same frame editor. Removing a display or deleting its frame does not delete the shared monitor. Delete or disable the monitor on the Monitors tab to stop its collection and alerts. Deleting a shared monitor leaves a clear “Missing monitor” message in its existing displays; edit those displays to choose another monitor.

Only enabled monitors that you added are sampled continuously. Discovery briefly enumerates hardware. Some hardware providers read a whole device to obtain an individual sensor. Frames that are hidden, rolled up, or on another profile still collect and alert. DesktopPossible must remain running; it is not a Windows service. A second app instance does not run a second collector.

## Optional health status and ranges

The existing display remains the default. In **Frames → Edit frame…**, select **Show health status and ranges** in a display's row, then **Save frame**. The checkbox is off for existing and newly added displays. Each display has its own choice: the same sensor can appear plainly in one frame and with health guidance in another, or twice within the same frame. Canceling the frame editor discards changes to that choice.

With guidance enabled, number cards show a status label, icon, colored value and accent, and range caption. Bars and gauges show colored range bands with a current-value marker. History charts add warning/critical lines and lightly shaded regions. Hover over the card for the range source and explanation. Green means normal, amber warning, red critical, and gray unknown/unavailable. CPU activity can be blue **Busy**, which is not a hardware fault. Color is always accompanied by text. Missing, stale or disabled readings never retain a green health status.

Configure shared thresholds in **Monitors → Edit… → Ranges & status**, or select a display and choose **Edit shared ranges…** in the frame editor. Saving shared ranges affects every opted-in display of that monitor; it is separate from saving a frame's display choices.

- **Automatic:** where the provider exposes CPU TjMax, suggested warning/critical thresholds are 15 °C and 5 °C below it, with a 2 °C recovery margin. Without a usable provider limit, temperature readings use the suggested fallbacks below, visibly labeled **Suggested fallback**. CPU distance-to-TjMax readings use suggested warning at 10 °C or less and critical at 5 °C or less. CPU utilization shows **Busy** from 90%, returning to normal below 88%. Other units, such as voltage, power and fan RPM, still need custom thresholds because their meaningful ranges depend on the device.
- **Custom:** choose **HighIsBad** or **LowIsBad**, enter warning and critical thresholds in the sensor's units, and choose a recovery margin. HighIsBad enters each band at or above its threshold; LowIsBad enters at or below it. The margin prevents flickering: for example, a high warning at 85 °C with a 2 °C margin clears only below 83 °C. Escalation is immediate on the next sample; margin applies only to recovery. Bar/gauge Min and Max remain display scale endpoints, not health thresholds.

Guidance requires no alert rules and never sends notifications or launches processes. Existing visual-alert borders continue to work even when the checkbox is off. Configure notification behavior separately on **Alerts**. A normal status means the reading is within the configured or suggested range, not that the whole device is guaranteed healthy. Typical CPU temperatures depend on system design and workload; see [Intel's temperature-range explanation](https://www.intel.com/content/www/us/en/support/articles/000057551/processors.html).

| Temperature reading | Suggested warning | Suggested critical |
|---|---:|---:|
| CPU | 85 °C | 95 °C |
| GPU core | 80 °C | 90 °C |
| GPU hotspot, junction or memory | 90 °C | 100 °C |
| Storage | 60 °C | 70 °C |
| Other temperature sensors | 70 °C | 85 °C |

These are application defaults, not device specifications; all use a 2 °C recovery margin. Actual limits vary by model, as documented by [Intel](https://www.intel.com/content/www/us/en/support/articles/000094759/processors.html) and [NVIDIA](https://nvidia.custhelp.com/app/answers/detail/a_id/2752). Provider limits take precedence over fallbacks; **Custom** takes precedence over both. The range editor previews the automatic values and starts a new custom override from those values. Existing custom values are preserved when opening the editor.

If a saved elevated helper predates provider metadata support, **Advanced → Update saved sensor helper…** enables that metadata after Windows approval. Temperature fallbacks work immediately even with the older helper, without another permission prompt. No alert rules or display opt-ins are created by these defaults.

## Thermal and other alert rules

Open the **Alerts** tab, choose a monitor under **Monitor for a new rule**, and click **Add rule…**. Select an existing rule to edit, enable/disable, or delete it. A rule marked **Monitor off** is enabled but its monitor is disabled. For each rule, configure:

| Setting | Behavior |
|---|---|
| Above | Trigger when readings remain strictly above the threshold for the breach duration. Recover strictly below the recovery threshold. |
| Below | Trigger strictly below; recover strictly above the recovery threshold. Useful for fan speeds. |
| NoData | Trigger when no valid reading has arrived for the configured timeout; recover on the next valid reading, including zero. Threshold fields are ignored. |
| Breach duration | Seconds of observed continuous breach. Zero triggers on the first bad sample. Sampling frequency limits how quickly a threshold rule can respond. |
| Recovery threshold | A separate safe threshold prevents repeated alerts when a reading fluctuates around the trigger. Equality does not trigger or recover. |
| Repeat interval | Zero sends once per episode; a positive interval allows reminders while the condition remains active. |
| Notify when recovered | Sends enabled notification/sound actions on recovery. Recovery never starts a process. |

For example, a temperature rule could trigger above **90 °C** for **10 seconds**, recover below **85 °C**, and remind every **300 seconds**. These are examples, not limits appropriate for every device: use the device manufacturer's operating specifications. Multiple rules can provide warning and critical levels.

Missing, failed, overdue, and nonfinite readings are unavailable, never zero. A missing sample breaks a pending threshold breach, preserves an already active threshold alarm, and suppresses its reminders until valid samples return. Use a separate NoData rule if you want notification of sensor loss. Choose a timeout longer than the normal sampling interval and expected startup warm-up. CPU usage needs two counter samples before its first valid reading.

Rules can combine:

- **Visual warning:** an orange-red border on every display of the monitor.
- **Desktop notification:** a brief DesktopPossible popup.
- **Sound:** the Windows exclamation sound.
- **Pushbullet:** a note to all account devices or the selected devices.
- **Launch a process:** run a chosen executable with arguments and an optional working directory.

Alert actions run independently of sampling. One failed action does not prevent the other selected actions. Options shows the most recent action error. Network failures are not automatically retried; configured reminders are later delivery opportunities. A bounded queue handles bursts of alarms; if it fills, Options reports skipped action events. There is no delivery replay after restarting DesktopPossible.

## Pushbullet

Create an access token in your [Pushbullet account settings](https://www.pushbullet.com/#settings/account), expand **Alerts → Pushbullet account**, enter the token, and choose **Save token**. Use **Check account / list devices** to confirm the account. This only lists devices; it sends no test notification.

The saved account is shared by all monitor rules. In a rule, enable **Pushbullet notification** and either keep **all devices** selected or load devices and select one or more. Unavailable saved device IDs remain visible so you can replace them. A failed or removed target never causes a fallback broadcast.

The token is encrypted for the current Windows user. A blank field uses the saved token when loading devices; **saving a blank field removes the token**. The credential is excluded from DesktopPossible full backups. Re-enter it when moving to a different Windows account or computer.

## Process actions

Choose an absolute `.exe` path and, optionally, an absolute working directory. Enter **one argument per line**. Each line is passed as one argument, so do not add shell quoting around a line just because it contains spaces. Supported placeholders are `{sensor}` (your monitor name), `{value}`, `{unit}`, and `{threshold}`. Values use a decimal point; unavailable values expand to `Unavailable`.

Arguments are passed directly to the executable without a command shell. To run a script, explicitly choose its interpreter and provide the script path as an argument. The action uses the desktop application's normal user permissions. If the desktop app itself is elevated, process actions are disabled; elevate only the sensor helper when needed.

If the previous process for that rule is still running, another launch is skipped. Different rules have independent process guards. Disabling a rule stops future launches but does not kill a process already started. Recovery events never launch processes. Restoring a full backup disables imported process actions; review and re-enable them explicitly.

## History and gaps

Each shared monitor retains **8 hours of full-frequency samples**, then **hourly average, minimum, and maximum values for another 7 days**. All history and alarm state live in memory and clear on restart. Monitor definitions, rules, frame layouts, and display settings persist.

Hourly buckets use UTC and contain the valid-sample count, sum, extrema, and missing-sample count. A partial boundary hour is retained until that entire hour expires, so the oldest summary can extend less than an hour beyond the nominal window. An hour with no valid readings has no numeric average. The chart shows local time, detailed recent readings, and older mean/minimum/maximum series. Lines break across absent hours; summaries with missing samples appear as isolated points. Chart drawing reduces dense data to a bounded number of points; it does not discard the retained full-frequency samples. A detailed drawing bucket containing missing samples is shown as a gap.

Sleep, provider failures, and long delays produce gaps. There is no burst of catch-up samples on wake. A gap does not count as continuous evidence of an excessive temperature. Turning the Windows clock backward does not duplicate or reorder stored samples; current values continue updating while history waits for UTC to advance past the last stored timestamp.

## Sensor access and troubleshooting

CPU total/logical-processor usage uses Windows performance counters; physical memory uses Windows memory APIs. Additional sensors come from [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor). Windows does not offer a universal reliable API for every CPU, GPU, motherboard, and fan temperature.

Unavailable displays include **Open Advanced…**, and the Monitors tab has the same troubleshooting shortcut. **Advanced** shows the current permission mode and detects the [PawnIO](https://pawnio.eu/) driver. If it is missing, choose **Install PawnIO…**. This explicit action downloads the official signed 2.2.0 installer, verifies its size, SHA-256, Windows signature, and publisher, then requests Windows permission to install the driver. Progress and errors appear inline. The helper restarts afterward to detect the newly installed driver. Nothing is installed automatically.

Try normal permissions first. If readings remain unavailable, **Enable elevated helper for this run…** requests elevation for a separate sensor process. The desktop app remains unelevated when started normally. The screen shows progress while Windows permission and discovery complete, and reports cancellation or failure. If DesktopPossible itself is already running as administrator, Windows will not request another elevation; Advanced explains this and asks you to restart normally. Windows UAC policy can also affect whether a prompt appears. After a successful permission change, all added, enabled monitors refresh immediately, even with an hourly sampling interval. History and alert state are preserved; disabled monitors stay disabled.

To remember elevation, select **Always start elevated (sensor helper only)** in **Advanced**. Approve the one-time Windows prompt. Setup creates an account-specific Windows scheduled task and a protected copy of the helper under `%ProgramFiles%\DesktopPossible Sensor Helper`. Subsequent manual launches and **Start with Windows** use that task without another UAC prompt. The existing Start with Windows setting still controls whether DesktopPossible starts at sign-in. The helper runs only while DesktopPossible needs it; the task has no independent logon trigger. The desktop app and alert processes keep their normal permissions.

This option requires an administrator account, Windows Task Scheduler and Windows Script Host, and a published single-file build. It does not store a password or change UAC policy. If Windows asks for credentials for a *different* administrator, use per-run helper elevation instead. Setup cancellation leaves the saved choice unchanged. The setting belongs to the Windows account on this computer, across profiles and app copies; backups do not enable it on another machine.

After updating DesktopPossible, **Update saved sensor helper…** appears in Advanced. Approve that action to replace the protected helper with the new build. **Use normal permissions** changes only this run; the saved choice still applies on the next launch. Uncheck **Always start elevated** to remove its scheduled task (Windows approval required), including before uninstalling or removing a portable copy. Protected helper files may remain on disk, but cannot start automatically after the task is removed. A helper failure falls back to normal access for the run rather than repeatedly requesting UAC; Advanced lets you retry.

| Symptom | What to check |
|---|---|
| Warming up | Wait for the next CPU sampling interval. |
| Sensor unavailable / access or driver | Click **Open Advanced…**. Install PawnIO if missing, then enable the elevated helper if needed. Some sensors can be listed without a usable value. |
| Reading overdue / provider busy | A provider is delayed. Windows and hardware collection are isolated; the next scheduled sample retries. |
| No hardware sensors, but Windows readings work | Read the discovery status. The helper may have failed or timed out. |
| Monitoring running in another instance | Configure monitoring in the first DesktopPossible instance. |
| Unable to load HardwareMonitoring.json | The original file is preserved and monitoring is read-only. Exit the app, repair or restore the file, and restart. |
| Pushbullet HTTP error | Check the saved account, selected devices, internet access, and account rate limits. |
| Process did not launch | Check its executable and directory, whether a previous run is still active, and whether the desktop app is elevated. |

## Backups and exports

Global settings are in `HardwareMonitoring.json` under the app's data root: `%LocalAppData%\DesktopPossible\Data` for MSI installs, or beside the executable for portable use. The protected token is in `HardwareMonitoring.credential` and is not included in full backups.

Full backups include shared monitor definitions and frame placements, but no historical samples or active alarm state. Restores disable process actions. A `.frame` export contains display references, not the global monitor definitions or credentials. Importing it into the same configuration reuses those monitors; on another machine, use **Configure monitors…** to bind missing displays to local monitors. Sensor identifiers are specific to the hardware/provider and may change after hardware replacement.

The current-profile factory reset removes that profile's displays, but preserves global monitors and alerts. Disable or delete those monitors in Options if you also want monitoring to stop.

See [implementation and testing](hardware-monitoring-development.md) for internal contracts and validation.
