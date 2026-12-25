# OptimizeClaw · 性能钳

![WorldBox Mod](https://img.shields.io/badge/WorldBox-Mod-orange)
![Game Version](https://img.shields.io/badge/game-0.51.2%20build%20719-orange)
![Loader](https://img.shields.io/badge/loader-NeoModLoader-blue)
![Version](https://img.shields.io/badge/version-1.2.0-green)
![License](https://img.shields.io/badge/license-MIT-green)

[中文](#中文) · [English](#english)

**[Steam 创意工坊订阅 / Subscribe](https://steamcommunity.com/sharedfiles/filedetails/?id=3863130837)** · **[下载 v1.2.0 压缩包 / Release zip](https://github.com/2678369588/OptimizeClaw/releases/download/v1.2.0/OptimizeClaw_v1.2.0.zip)**

![OptimizeClaw 封面](docs/images/cover.jpg)

---

## 中文

**性能钳（OptimizeClaw）** 是《WorldBox》（0.51.2 build 719）的独立性能优化、模组耗时画像与同图 A/B/A 基准模组，基于 NeoModLoader 和 Harmony 实现。它能减轻原版镜头外闲置单位 AI 与表现层的重复计算，量出其他模组每帧耗时花在哪里，并把「原版 → 性能钳 → 原版」的三段测试放在同一张存档上对照跑完。v1.2.0 加入右上角一键中英文切换并保存。

它不依赖任何其他模组。与史钳（[ChronicleClaw](https://github.com/2678369588/ChronicleClaw)）同时安装时，两者不改对方的文件，也不修改游戏存档。

### 特性

- **中英文界面一键切换（1.2.0 新增）**：右上角 `English` / `中文` 按钮立即切换并写入 `OptimizeClaw/config.json` 的 `language` 字段（默认中文）。覆盖四个页签、开关名与说明、预设显示名、11 项自检与全部导出报告。不改游戏本体语言，内部预设键保持 `均衡` / `原版基准` / `极限减压` 不变；已跑过自检时切换语言会自动按新语言重跑一次自检。

![中英文切换](docs/images/language-switch.jpg)

- **三档预设与逐项开关**：原版基准（全关并精确还原记录参数）、均衡推荐、极限减压；也可在「开关」页逐项微调 AI 错峰步幅、b3 索敌、名称牌、小地图、调试绘制、音频减负与 GC 等。硬编码安全底线和豁免对象写死在面板顶部与代码黑名单里。

![优化开关中英对照](docs/images/toggles.jpg)

- **模组耗时画像 + 原生主循环分解**：只在手动开启的测量窗口内用只读 Stopwatch 计时其他模组的 `Update` / `LateUpdate` / `OnGUI` 和扫描函数；同页给出游戏内置 Bench 的 **19 个子系统**耗时分解（64 帧滑动均值）。窗口外钩子只做一次布尔判断。

![模组画像与原生主循环分解](docs/images/profiler.jpg)

- **A/B/A 基准与 SaveGuard 保护**：读档前开启 SaveGuard 拦截自动存档、手动保存、删档和预览写入，锁定镜头与倍率，按 `A1 原版 → B 性能钳 → A2 原版` 采样并剔除每相前 1.5s 预热；结束、中止或退出统一恢复环境与参数。报告记录模拟步墙钟、tick 数、每模拟步耗时、FPS、原生 19 子系统和 AI 跳过率。

![三轮基准实测数据表](docs/images/benchmark.jpg)

- **11 项实机自检**：面板一键运行并导出中英文自检报告。

![中英文自检各 11/11 全过](docs/images/selftest.jpg)

### 优化手段与安全边界

1. **核心计时与寻路零干预**：15 个核心计时器、寿命、饥饿、自然死亡、冻结、寻路与任务校验方法硬编码零钩子（自检第 2 项核查）。
2. **闲置 AI / 决策错峰**：只对离屏（`!is_visible`）、非战斗、非移动/外力/磁石、非最爱、非镜头跟随、非玩家操控、非 `_update_done` / `_beh_skip` / 无意识的闲置单位按 `absId % stride != tick % stride` 跳过错峰。步幅 2（均衡）实测候选跳过率 **49.6%**。国王可在设置里豁免。
3. **原生任务参数闭环**：`b3_findEnemyTarget` 的 `random_tick_skips` 从原生 `5` 改为均衡 `12` / 极限 `22`，按 Job 实例记录原值，切原版、关开关或退出时精确还原并清理失效引用。
4. **表现层减负**：名称牌静止时隔帧刷新；`MapBox.redrawMiniMap(false)` 非强制重绘限频 10Hz（`force=true` 强制重绘放行）；调试绘制只切白名单项并在退出时恢复。
5. **音频表现层减负（AudioGate）**：给 4 个纯音频轮询方法（`MusicBox.checkVolumes`、`updateMainFmodParams`、`countUnitsInZones`、`countSpecialTilesInChunks`）加 `0.1–0.25s` 时间门，`MusicBox.update` 主体不挂钩子。音乐播放、音量设置和音效触发逻辑不改。
6. **GC 与异常熔断**：暂停期仅在非 SmoothLoader 读图、托管内存增长超过 32MB 且冷却 20s 后做非阻塞 `GC.Collect(1, Optimized, false)`。热路径钩子异常 fail-open 放行原版，单通道反复出错自动关闭该功能并写日志。

### 11 项自检清单

1. 核心 Harmony 钩子状态（15 项，实测 15/0）。
2. 计时器 / 移动 / 寻路零干预黑名单（15 个核心方法零钩子）。
3. 原版模式切换与精确恢复（步幅与相关参数归零、恢复）。
4. 原生 `b3` 索敌任务参数闭环（`random_tick_skips` 记录与还原）。
5. AI 错峰保护对象零误伤审计（世界内存活单位抽样，实测误命中 0）。
6. 模组耗时画像挂接（只读计时方法挂接；实测含史钳环境挂接 20 个方法，数量随已装模组变化）。
7. 音频表现层节流门控与钩子核验（0.1–0.25s 时间门、4 个钩子，`MusicBox.update` 主体无钩子）。
8. 帧率上限与 vSync 联动规则（纯规则测试，不改当前画面设置）。
9. 原生 Bench 采集与还原闭环（切换并恢复 `bench_enabled`）。
10. 配置与数据目录读写。
11. 中英文切换与配置持久化（`zh` / `en` JSON 读写往返，`preset` 规范键不变）。

实测结果：中文 **11/11**、英文 **11/11** 通过；对 `Assembly-CSharp` 的非公开直接 IL 引用经 Cecil 静态审计为 **0**；两轮完整中英文会话 `Player.log` 异常与 GUI 错误为 **0**。

### 实测基准（2026-12-26，save2、x5、均衡预设、锁 60 帧）

测试环境：WorldBox 0.51.2 build 719，存档 `save2`（Stolen Archipelago），倍率 `x5`，均衡预设（含音频减负），`vSync=0`、`targetFrameRate=60`。三轮报告与完整数据保存在仓库说明和本地 `benchmark_report.md/.json` 中，原始未筛选结果如下：

| 轮次 | 版本 / 界面 | 时长 | 平均 FPS（原版均值→B） | 每模拟步 ms（A1→B→A2） | 相对均值 | 存活单位末值（A1→B→A2） | AI 跳过 | 名称牌子项（A1/B/A2 ms） |
|---|---|---|---|---|---|---|---|---|
| 轮 1 | 1.1.0 中文 | 10s/相 | 58.3 → 58.4（+0.2%） | 4.43 → 3.77（均值口径） | **-15.0%** | — | 49.6% | 0.136 / 0.077 / 0.142（-44.8%） |
| 轮 2 | 1.1.0 中文 | 12s/相 | 59.0 → 59.2（+0.3%） | 3.78 → 3.12 → 3.82 | **-17.9%** | 801 → 815 → 827 | 49.6% | 0.123 / 0.152 / 0.112（+29.4%，反向噪声） |
| 轮 3 | 1.2.0 英文 | 12s/相 | 58.9 → 59.1（+0.4%） | 4.44 → 3.73 → 3.51 | **-6.3%** | 784 → 647 → 656 | 49.6% | 0.127 / 0.074 / 0.118（-39.3%） |

**怎么读这张表：**
- **前两轮基线干净**：人口稳步增长，两次原版阶段（A1 / A2）的每模拟步耗时相差约 1%（轮 2 为 `3.78` 与 `3.82ms`）。在干净基线上，B 阶段每模拟步耗时下降 **15.0%** 和 **17.9%**。
- **第 3 轮不能当纯收益看**：B 阶段内发生了大量单位死亡（存活数从 784 掉到 647，A2 末才 656）。A2 原版测到的是人口已经减少后的轻世界（`3.51ms`），所以 `-6.3%` 混入了人口下降本身的影响；同理也不能只取 A1→B 的 `-15.9%` 说成全是模组省的。第 3 轮验证的是 1.2.0 英文界面下完整基准流程和英文报告输出正常，优化代码与 1.1.0 相同。
- **锁 60 帧时 FPS 几乎不动**：帧率被限制在 60，模拟省下的几毫秒先变成帧内空余时间，平均 FPS 只变动 `+0.2%` 到 `+0.4%`。看收益要看每模拟步耗时；更高倍率或更重负载的场景这三轮没有测，不据此给数。
- **子项噪声如实保留**：`nameplates` 在轮 1 和轮 3 下降明显，轮 2 却反向 `+29.4%`，说明小占位子项有轮间噪声。`music_box` 三轮绝对差都在 `0.015–0.017 ms/帧` 左右（噪声级），音频减负的意义是减少数千次原生 FMOD 字符串轮询，不是这几百分之一毫秒。
- **SaveGuard 口径**：它的拦截计数包含 `AutoSaveManager.update` 每帧空方法的跳过次数，不等于磁盘写入次数。测试只改内存，`map.wbox` 本体哈希不变（游戏读档时自己会刷新 `map.meta` 的时间戳）。
- **画像独立性**：测试环境装有史钳，所以画像排行里能看到 `ChronicleClawHost.Update` 等条目；性能钳自身的优化针对原版 AI、表现层与音频轮询，不强制要求安装史钳。

### 安装与使用

1. 安装 [NeoModLoader](https://github.com/WorldBoxOpenMods/ModLoader/releases/latest) 并在游戏设置开启实验模式。
2. 在 [Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3863130837) 订阅，或从 [Release](https://github.com/2678369588/OptimizeClaw/releases/latest) 下载 `OptimizeClaw_v1.2.0.zip` 解压，把 `OptimizeClaw/` 放进 `WorldBox/Mods/`。
3. 完全退出并重启游戏，进世界按 **F10** 或左侧「性能钳 / OptClaw」按钮开窗口。右上角切中英文。
4. 详细参数、文件触发器与报告字段见 [`OptimizeClaw/README.md`](OptimizeClaw/README.md)，手动安装细节见 [`OptimizeClaw/INSTALL.md`](OptimizeClaw/INSTALL.md)。

### 文件触发器（位于 `<游戏根>/OptimizeClaw/`）

模组消费后自动删除 `.on` 文件：

| 文件 | 内容示例 | 产物 |
|---|---|---|
| `_bench.on` | `save=save2 seconds=12 speed=x5 quit=0` | `benchmark_report.md/.json`、`_bench.done` |
| `_selftest.on` | （空文件即可） | `selftest_report.md`、`_selftest.done`（按当前界面语言输出） |
| `_prof.on` | `seconds=10` | `mod_profile_manual.md` |
| `_preset.on` | `均衡` / `原版基准` / `极限减压` | `_preset.done` |
| `_lang.on` | `zh` 或 `en` | 切换并保存语言、写 `_lang.done`（内容 `zh` / `en`） |
| `_panel.on` | `0`–`3` | 打开面板对应页签并复位滚动到顶部 |

### 从源码构建

- 目标框架 **.NET Framework 4.8**，C# 7.3，需安装 .NET SDK。
- 前置：本机已安装 NML 并启动过一次游戏，使 `worldbox_Data/StreamingAssets/mods/NML/Assembly-CSharp-Publicized.dll` 生成。
- 编译期引用（均不随仓库分发）：`worldbox_Data/Managed/UnityEngine*.dll`、`Assembly-CSharp-firstpass.dll`、`StreamingAssets/mods/NeoModLoader.dll`、`NML/Assembly-CSharp-Publicized.dll`、`NML/Assemblies/0Harmony.dll`。

```bash
cd OptimizeClaw
# 工程目录向上 4 级内能找到 worldbox_Data/Managed 时自动探测：
dotnet build OptimizeClaw.csproj -c Release
# 或显式指定：
dotnet build OptimizeClaw.csproj -c Release -p:WB="E:/path/to/worldbox/"
```

产物在 `bin/Release/net48/OptimizeClaw.dll`。Windows 也可直接运行 `build.bat "<游戏根目录>"` 自动编译并复制到 `<游戏根>/Mods/OptimizeClaw/`。注意：本仓库 Release 压缩包里的 `OptimizeClaw.dll` 是已实机跑过自检与基准的版本（MD5 `2891FD1151EF5A8409192B59D350C428`）。

### 已知小瑕疵与边界

- v1.2.0 英文基准报告正文的结论段末尾有两处标点仍是中文（`。` 与 `，`），不影响数值与功能。
- 画像「性能钳自动挂接」只统计 `Mods` 来源的非框架程序集，Unity / NML 自身的底层循环不在画像列表里；要看原版分解请用「模组画像」页下方的原生 Bench 19 子系统表。

### AI 使用声明

- 代码、文档与中英词表在 AI 辅助下完成，模组图标为 AI 生成；架构、功能决策与验收标准由作者确定并逐条审阅。
- 未复制其他 mod 的代码或素材；仓库不含游戏本体二进制，游戏程序集仅在编译期引用。

MIT License © 2678369588

---

## English

**OptimizeClaw** is a standalone performance, profiling and same-save A/B/A benchmarking mod for **WorldBox 0.51.2 (build 719)**, built on NeoModLoader and Harmony. It reduces repetitive work in vanilla off-screen AI and presentation layers, shows where other mods spend CPU time, and compares Vanilla → OptimizeClaw → Vanilla on the same loaded save. Version 1.2.0 adds a one-click Chinese / English switch with persistence.

It runs standalone — **ChronicleClaw is not required**. When installed alongside ChronicleClaw, neither mod edits the other's files or game saves.

### Features

- **Chinese / English UI switch (new in 1.2.0)**: the top-right `English` / `中文` button switches immediately and saves `language` to `OptimizeClaw/config.json` (default `zh`). It covers all four tabs, toggle labels and descriptions, preset display names, the 11 self-tests and exported reports. Game language and internal preset keys (`均衡` / `原版基准` / `极限减压`) stay unchanged; if self-tests already ran, switching re-runs them in the new language.
- **Three presets plus per-feature toggles**: Vanilla (all off, exact parameter restore), Balanced (recommended) and Max Relief, with individual sliders/toggles for AI stride, target-scan jobs, nameplates, minimap, debug draws, audio polling and GC.
- **Mod profiler + native main-loop breakdown**: read-only `Stopwatch` timing of other mods' `Update` / `LateUpdate` / `OnGUI` and scan methods inside manual measurement windows, plus the game's built-in Bench breakdown across **19 subsystems** (64-frame moving averages). Outside windows hooks only run a single boolean check.
- **A/B/A benchmark with SaveGuard**: SaveGuard hooks autosave, manual save, delete and preview writes before loading the save; camera and speed are locked, and `A1 vanilla → B OptimizeClaw → A2 vanilla` runs with a 1.5s warmup dropped per phase. Cleanup restores settings on finish, abort or exit.
- **11 live self-tests**: run from the panel in Chinese or English and export reports.

### What it touches — and what it never touches

- **Zero hooks on 15 core methods**: simulation timers, lifespan, hunger, natural death, frozen checks, pathfinding and task verification are on a hardcoded blacklist (checked by self-test item 2).
- **Idle off-screen AI staggering**: skips `b6_updateAI` / `b6_0_updateDecision` only for off-screen idle units (`!is_visible`, no attack target, not moving/pushed/grabbed by magnet, not favored, not followed by camera, not player-controlled, not already updated/skipped). At stride 2 (Balanced), measured candidate skip rate is **49.6%**. Kings can be exempted.
- **Vanilla `random_tick_skips`**: adjusts `b3_findEnemyTarget` from vanilla `5` to `12` (Balanced) or `22` (Max Relief), recorded per Job instance and restored on preset switch, toggle-off or exit.
- **Presentation relief**: static nameplates skip every other pass; non-forced `redrawMiniMap(false)` capped at 10 Hz (forced redraws always pass); debug draws only toggle a whitelist and restore on exit.
- **Audio polling relief**: adds 0.1–0.25s time gates to 4 audio polling methods (`MusicBox.update` itself has no hook). Playback and volume logic are untouched.
- **Pause GC and fail-open**: non-blocking `GC.Collect(1, Optimized, false)` only while paused (outside loading screens) after memory growth and cooldown thresholds; hook exceptions fail open to vanilla.

### Measured results (2026-12-26)

All three runs used `save2` (Stolen Archipelago), speed `x5`, Balanced preset (audio relief on) and a 60 FPS cap (`vSync=0`, `targetFrameRate=60`):

| Run | Build / UI | Duration | Avg FPS (vanilla mean → B) | Sim ms/tick (A1 → B → A2) | Vs vanilla mean | Alive units (A1 → B → A2) | AI skip |
|---|---|---|---|---|---|---|---|
| 1 | 1.1.0 ZH | 10s/phase | 58.3 → 58.4 (+0.2%) | 4.43 → 3.77 (mean basis) | **-15.0%** | — | 49.6% |
| 2 | 1.1.0 ZH | 12s/phase | 59.0 → 59.2 (+0.3%) | 3.78 → 3.12 → 3.82 | **-17.9%** | 801 → 815 → 827 | 49.6% |
| 3 | 1.2.0 EN | 12s/phase | 58.9 → 59.1 (+0.4%) | 4.44 → 3.73 → 3.51 | **-6.3%** | 784 → 647 → 656 | 49.6% |

How to read these numbers honestly:
- **Runs 1 and 2 have clean baselines**: population grew steadily and the two vanilla phases were close (Run 2: `3.78` and `3.82ms`). On those baselines, per-simulation-step wall time dropped **15.0%** and **17.9%**.
- **Run 3 is not a clean gain measurement**: heavy unit deaths occurred during phase B (alive count fell from 784 to 647, ending at 656). Phase A2 measured a lighter post-death world (`3.51ms`), so `-6.3%` mixes population loss with the mod's effect (and cherry-picking A1→B alone would overstate it). Optimization code is identical to 1.1.0; Run 3 verifies the v1.2.0 English benchmark flow and report.
- **Why FPS barely changes**: with the frame rate capped at 60, simulation time saved turns into idle frame budget, so average FPS moves only `+0.2%` to `+0.4%`. Judge per-tick simulation time instead. Higher speeds and heavier worlds were not measured in these three runs.
- **Sub-item noise is kept as measured**: `nameplates` improved in Runs 1 (`-44.8%`) and 3 (`-39.3%`) but moved `+29.4%` the other way in Run 2. `music_box` differs by only ~`0.015–0.017 ms/frame` (noise level); audio relief's real effect is skipping thousands of FMOD string polls.
- **SaveGuard counting**: the blocked counter includes per-frame empty `AutoSaveManager.update` skips and does not equal disk write count. Only in-memory state is tested (`map.wbox` hashes stay unchanged; the game itself refreshes `map.meta` timestamps on load).
- **Self-tests and audit**: 11/11 pass in Chinese, 11/11 PASS in English; 15 core Harmony patches OK; static Cecil IL audit found **0 non-public direct references** into `Assembly-CSharp`; 0 exception or GUI-error lines in `Player.log`. Self-test item 6 hooked 20 read-only methods in a setup with ChronicleClaw loaded — that count depends on which mods are installed.

### Install and build

1. Install [NeoModLoader](https://github.com/WorldBoxOpenMods/ModLoader/releases/latest) and enable experimental mode in game settings.
2. Subscribe on [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3863130837) or download `OptimizeClaw_v1.2.0.zip` from [Releases](https://github.com/2678369588/OptimizeClaw/releases/latest) and put `OptimizeClaw/` into `WorldBox/Mods/`.
3. Fully quit and restart the game, then press **F10** or click the left **OptClaw / 性能钳** button. Toggle language with the top-right button.
4. Build from source: `cd OptimizeClaw && dotnet build OptimizeClaw.csproj -c Release -p:WB="E:/path/to/worldbox/"` (auto-detects `WB` if placed within 4 levels of the game root). Needs NML's `Assembly-CSharp-Publicized.dll` (generated after first launch with NML). Output: `bin/Release/net48/OptimizeClaw.dll`. On Windows, `build.bat "<game root>"` builds and deploys automatically. More details: [`OptimizeClaw/INSTALL.md`](OptimizeClaw/INSTALL.md).

### Known minor issue

Two trailing punctuation marks (`。` and `，`) in the v1.2.0 English benchmark report stay Chinese; values and formatting are unaffected.

### AI Disclosure

Code, documentation and Chinese/English string tables were produced with AI assistance, and the mod icon is AI-generated. Architecture, feature decisions and acceptance criteria were set by the author, who reviewed every result. No code or assets were copied from other mods, and no game binaries are included in this repository.

MIT License © 2678369588
