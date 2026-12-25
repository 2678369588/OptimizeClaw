# OptimizeClaw · 性能钳（v1.2.0）

WorldBox 0.51.2（build 719）+ NeoModLoader（NML）+ Harmony 的独立性能优化、模组耗时画像与 A/B/A 同图基准模组。支持中文 / English 界面一键切换并保存。模组独立于 ChronicleClaw（史钳），单独安装即可使用；与史钳同时安装时互不修改对方文件、不修改任何游戏存档。

## 安装与位置

- 下载方式：[Steam 创意工坊订阅](https://steamcommunity.com/sharedfiles/filedetails/?id=3863130837)（在线自动更新），或 GitHub Release `OptimizeClaw_v1.2.0.zip` 手动解压。

- 发布包安装：从 GitHub Release 下载 `OptimizeClaw_v1.2.0.zip`，把里面的 `OptimizeClaw/` 整个文件夹放进 `<游戏根>\Mods\`，即 `<游戏根>\Mods\OptimizeClaw\`。文件夹内应有 `OptimizeClaw.dll`、`mod.json`、`icon.png`、`README.md`。
- 前置条件：WorldBox 0.51.2（build 719）+ NeoModLoader，并在游戏设置中开启实验模式。
- 源码编译（目标 .NET Framework 4.8，C# 7.3，需 .NET SDK；先完全退出游戏）：
  1. 确认已安装 NML 并启动过一次游戏（生成 `Assembly-CSharp-Publicized.dll`，`mod.json` 里 `UsePublicizedAssembly` 为 `true`）。
  2. `dotnet build OptimizeClaw.csproj -c Release`（工程在 `<游戏根>\.workbuddy\optimize\` 或仓库源码目录内可自动探测游戏根目录）。
  3. 仓库目录不在游戏根目录附近时，显式传入游戏根目录：`dotnet build OptimizeClaw.csproj -c Release -p:WB="E:/path/to/worldbox/"`（Windows 批处理可直接运行 `build.bat`，也可 `build.bat "E:\path\to\worldbox"` 指定游戏根目录）。
  4. 产物在 `bin\Release\net48\OptimizeClaw.dll`，复制到 `<游戏根>\Mods\OptimizeClaw\OptimizeClaw.dll` 后启动游戏。NML 只在启动时加载 DLL，换 DLL 必须完全退出游戏再开。
- 编译期引用（均来自本机游戏与 NML，仓库不含这些二进制）：`worldbox_Data\Managed\UnityEngine*.dll`、`Assembly-CSharp-firstpass.dll`、`worldbox_Data\StreamingAssets\mods\NeoModLoader.dll`、`NML\Assembly-CSharp-Publicized.dll`、`NML\Assemblies\0Harmony.dll`。
- 运行数据与报告目录：`<游戏根>\OptimizeClaw\`（`config.json`、`status.json`、`selftest_report.md`、`benchmark_report.md/.json`、`mod_profile_*.md`）。

## 使用

- 按 **F10** 或点击左侧「**性能钳**」（英文界面为 `OptClaw`）青色按钮开关窗口。按钮默认位置不与史钳「史钳」入口重叠，可拖动并持久化。
- **中英文切换**：窗口右上角有 `English` / `中文` 切换按钮。默认中文；选择写入 `OptimizeClaw/config.json` 的 `language` 字段（`zh` 或 `en`），重启游戏后保持。
  - 覆盖范围：四个页签标题与正文、开关名称与说明、预设按钮显示名、状态提示、11 项自检的名称与详情、基准 / 画像 / 自检导出的报告文本。
  - 不改游戏本体语言。内部规范值保持不变：`preset` 仍是 `均衡` / `原版基准` / `极限减压`，自检结果内部值仍是 `通过` / `失败` / `跳过`，所以 `_preset.on` 等外部文件触发器在英文界面下照常用原键值。
  - 若本次会话已经跑过自检，切换语言会立刻按新语言自动重跑一次自检，避免列表残留旧语言（自检过程会恢复所改参数的原值）。
  - 已知小瑕疵：v1.2.0 英文基准报告里 A/B/A 结论段末尾有一两处中文标点（`。` 和 `，`）未换成英文标点，不影响数值与功能。
- 四个页签：
  - **总览 / Overview**：一键三预设（原版基准（全关）`Vanilla` / 均衡推荐 `Balanced` / 极限减压 `Max Relief`）、实时 FPS / 帧耗时 / 模拟耗时 / AI 错峰步幅与跳过比例 / 托管内存、快捷开关（含**音频轮询减负**与**原生计时采集开关**）、暂停期低峰 GC 状态。
  - **优化开关 / Toggles**：逐项开关 AI 错峰、决策错峰、自适应调度（基准 AI 步幅、推荐 2 均衡 / 3 极限）、原生任务减负（b3 索敌 `random_tick_skips`）、名称牌静止隔帧、小地图刷新限频、调试绘制清理、音频表现层减负、智能 GC、国王豁免等，顶部标注硬编码安全底线。
  - **模组画像 / Profiler**：手动开启测量窗口（面板提供 8 秒 / 20 秒，触发器支持 3–60 秒）做只读 Stopwatch 采样，查看其他模组（`Update` / `LateUpdate` / `OnGUI` 与扫描函数）耗时排行并导出 md 报告；含 **`simBoxMs`/`spriteMs` 等子项**与**「游戏主循环耗时分解」卡片**（游戏内置 Bench 19 个子系统采集、64 帧滑动均值）。画像计时仅在测量窗口内累计，窗口外钩子只做一次布尔判断。
  - **基准与自检 / Bench & Test**：选择或输入存档槽位（如 `save2` 或 `current`）、每阶段秒数（5–60，面板预设 8s / 12s / 20s）、倍率（如 `x5`），一键跑 **A1 原版 → B 性能钳 → A2 原版** 同图基准（报告含原生 Bench 子系统 A/B 对比与 `simBoxMs`/`spriteMs` 列；绝对差 <0.1ms 时标注噪声级不显示虚高百分比）；下方一键运行 **11 项自检**并写出报告。

## 优化原理与保护边界

1. **不碰核心生命 / 计时逻辑**：`u8_checkUpdateTimers`、`updateParallelChecks`、`updateNutritionDecay`、`u1_checkInside`、`u4_deadCheck`、`u6_checkFrozen`、`b1_checkUnderForce`、`b4_checkTaskVerifier`、`b5_checkPathMovement` 等 15 个核心计时 / 寿命 / 移动 / 寻路方法全部零钩子（自检第 2 项逐项核查）。
2. **离屏闲置 AI / 决策错峰**（`Actor.b6_updateAI`、`Actor.b6_0_updateDecision` Harmony Prefix）：
   只针对「非 `_update_done`、非 `_beh_skip`、非无意识、非附身、有 AI 系统、离屏（`!is_visible`）、无攻击目标、非外力 / 移动 / 滞空 / 被攻击 / 磁石 / 战斗任务、非最爱、非镜头跟随 / 焦点、非玩家操控、非国王（可关）」的闲置单位，按 `absId % stride != SimTick % stride` 均匀错开。步幅 2（均衡预设）时实测候选跳过率 **49.6%**。
3. **原生 `random_tick_skips` 任务减负**：只调 `b3_findEnemyTarget`（原生 5，均衡 12、极限 22），原值按 Job 实例记录；切回原版、关闭开关或退出游戏时精确还原并清理失效引用。
4. **表现层减负**：名称牌在镜头、鼠标、悬停均不变时隔帧刷新；`MapBox.redrawMiniMap(false)` 限频到 10Hz（`pForceAll=true` 强制重绘放行，脏块留在 `tiles_dirty` 不丢绘制）；调试视觉开关只关显式白名单项并在退出时恢复。
5. **音频表现层轮询减负（AudioGate）**：给 `MusicBox.checkVolumes`、`MusicBox.updateMainFmodParams`、`MusicBox.countUnitsInZones`、`MusicBox.countSpecialTilesInChunks` 四个纯音频表现层方法挂 0.1–0.25s 时间门（`MusicBox.update` 主体不挂钩子，自检第 7 项核验），减少重复的原生 FMOD 字符串参数轮询与声源遍历；不改音乐播放、音量设置或音效语义。
6. **暂停期低峰 GC**：只在暂停且非 SmoothLoader 读图、托管内存增长超 32MB 且冷却 20s 后做非阻塞 `GC.Collect(1, Optimized, false)`；另有手动完整 GC 按钮。
7. **帧率上限与 vSync 规则**：选显式 FPS 上限档位时关 `vSync` 让 `targetFrameRate` 生效；选「保持默认 / Default」时恢复玩家原来的 `targetFrameRate` 与 `vSync`（自检第 8 项纯规则测试核验，测试本身不改当前画面设置）。
8. **异常熔断与还原**：热路径钩子异常 fail-open 放行原版；单通道异常超阈值自动关闭该开关并在日志说明。切「原版基准（全关）」或退出模组时，把记录的 Job 参数、名称牌 / 小地图 / 调试开关、`bench_enabled` 等恢复为进入模组前的原值。

## 存档保护（SaveGuard）与 A/B/A 基准纪律

- 基准开始**在读档之前**就开启 `SaveGuard.Active`，用 Harmony Prefix 拦截 `AutoSaveManager.update/autoSave/checkClearSaves` 与 `SaveManager.saveWorldToDirectory/saveMapData/saveToCurrentPath/saveMetaIn/saveStatsIn/saveImagePreview/deleteSavePath`。
- **`saveGuardBlocked` 计数口径**：`AutoSaveManager.update` 每帧都会被调用，因此该计数包含大量被跳过的每帧空方法调用，**不等于发生了同等次数的磁盘写入**。
- 测试期间：锁定镜头位置 / orthoSize / `_target_zoom`、锁定倍率（默认 `x5`）、解除暂停、关闭 `ScrollWindow` 弹窗、临时 `Application.runInBackground = true`。
- 每阶段剔除前 1.5 秒预热再正式采样；模拟墙钟用 `MapBox.checkMainSimulationUpdate` Stopwatch 计时（包裹 `updateSimulation` 模拟步循环），同时统计模拟 tick 数与每模拟步 ms，避免把帧率差异当成模拟提速。
- 正常结束、手动中止、退出游戏或关闭窗口统一走 `CleanupEnvironment()` 恢复环境与设置并释放 SaveGuard。测试只改内存，**不把测试世界写回游戏存档**（`map.wbox` 等存档本体文件 MD5 前后一致；读档时游戏自身会刷新 `map.meta` 里的 `timestamp` 载入时间戳）。

## v1.2.0 新增与实测（2026-12-26）

### 改动
1. **中英文界面切换（新增 `Loc.cs`）**：右上角按钮或 `_lang.on` 触发器切换，写入 `config.json` 持久化；覆盖 UI、11 项自检与全部导出报告；保持内部规范键不变。
2. **新增第 11 项自检「中英文切换与配置持久化」**：验证 `language` 字段 JSON 序列化 / 反序列化往返（`zh`/`en`）以及预设、自检结果内部规范键不变。自检总数从 10 项变为 **11 项**。
3. **修复跨页签滚动位置残留**：无人值守触发器 `_panel.on` 调用的 `OpenTab(int)` 原先只切页签下标不清 `_scroll`，从滚动过的页签切走再切回会停在半屏位置；现在 `OpenTab` 与鼠标点页签按钮一样同时把 `_scroll` 归零。
4. 历史 `config.json` 没有 `language` 字段时按默认 `zh` 处理，老配置升级不需要手工迁移。

### 自检、审计与稳定性实测
- 中文自检：**11 通过 / 0 失败 / 0 跳过**（`2026-12-26 03:39:10`）。
- 英文自检：**11 PASS / 0 Fail / 0 Skip**（`2026-12-26 03:36:00`）。
- 核心 Harmony 补丁：**15 成功 / 0 失败**。模组画像挂接：在同时装有史钳的环境挂接 **20 个只读计时方法**（画像挂接扫描 `Mods` 下已加载模组程序集，不强制要求安装史钳；不装史钳时挂接方法数随当前已加载模组变化）。
- 纯 Cecil 静态 IL 审计：对原版 `Assembly-CSharp` 直接引用 112 处，**非公开直接 IL 访问 = 0**。
- 两轮完整会话（含真实鼠标点击右上角按钮双向切换、英文态应用 `原版基准` 预设再切回 `均衡`、跑完整 A/B/A 基准）`Player.log` 异常 / GUILayout 错误行数均为 **0**。

### 三轮 A/B/A 基准对照（`save2` `Stolen Archipelago`，倍率 `x5`，均衡预设含音频减负，锁 60 帧 `vSync=0`、`targetFrameRate=60`）

| 轮次 | 版本 / 界面 | 采样时长 | FPS 原版均值→B | 模拟 ms/步（A1→B→A2） | 模拟每步相对均值 | 原版 A1/A2 FPS 偏差 | 存活单位末值（A1→B→A2） | AI 跳过 |
|---|---|---|---|---|---|---|---|---|
| 轮 1 | 1.1.0 中文 | 10s/相 | 58.3 → 58.4 | 4.43 → 3.77（均值口径） | **-15.0%** | 0.1% | — | 49.6% |
| 轮 2 | 1.1.0 中文 | 12s/相 | 59.0 → 59.2 | 3.78 → 3.12 → 3.82 | **-17.9%** | 1.1% | 801 → 815 → 827 | 49.6% |
| 轮 3 | 1.2.0 英文 | 12s/相 | 58.9 → 59.1 | 4.44 → 3.73 → 3.51 | **-6.3%** | 1.6% | 784 → 647 → 656 | 49.6% |

**三轮怎么解读（不挑数）：**
1. **每模拟步耗时**：前两轮人口稳步变化、两次原版阶段（A1/A2）模拟耗时接近（轮 2 为 `3.78` 与 `3.82ms`，差约 1%），B 阶段降到 `3.77ms`（轮 1 相对均值 -15.0%）和 `3.12ms`（轮 2 相对均值 -17.9%）。这两轮基线干净，性能钳确实降低了每模拟步的墙钟耗时。
2. **第 3 轮（1.2.0 英文界面）为什么只有 -6.3%**：第 3 轮的一分钟里世界人口大幅变动——A1 结束时 784，B 阶段内大量单位死亡降到 647，A2 结束时才 656。A2 原版测的是人口已经大幅减少后的更轻世界（`3.51ms`），不能和 A1（`4.44ms`）直接取平均当基线，所以本轮 `-6.3%` 混进了人口下降本身的影响，不能当作纯粹的模组收益（同理也不能单看 A1→B 的 -15.9% 说全是模组省的）。第 3 轮主要验证的是英文界面下完整基准流程能正常跑完并写出英文报告，优化代码本身与 1.1.0 相同。
3. **FPS 几乎不动的原因**：三轮 `vSync=0`、`targetFrameRate=60` 锁在 60 帧，平均 FPS 都在 `58.3–59.2` 附近贴近上限。模拟省下的几毫秒先变成帧内空余时间，平均 FPS 只变动 `+0.2%` 到 `+0.4%`。所以看收益主要看**每模拟步耗时**，不要把锁 60 帧下的 FPS 差当作优化幅度；更高倍率或更重负载下的收益未在这三轮中测量，不作承诺。
4. **原生 Bench 子项（ms/帧）**：
   - `nameplates`：轮 1 `0.136 / 0.142 → 0.077`（-44.8%），轮 3 `0.127 / 0.118 → 0.074`（-39.3%），这两轮下降明确；**轮 2 为 `0.123 / 0.112 → 0.152`（+29.4%）反向波动，不计作收益**，三轮并列如实保留。
   - `music_box`：轮 1 `0.044 / 0.046 → 0.027`，轮 2 `0.041 / 0.042 → 0.026`，轮 3 `0.039 / 0.040 → 0.025`。**绝对差都在 0.015–0.017ms/帧左右（噪声级）**，确定性价值是减少数千次原生 FMOD 字符串参数轮询，不是毫秒数本身。
5. **SaveGuard**：拦截计数含每帧空方法跳过（轮 1 为 `2590`、轮 3 为 `3055`）；基准后 `save1`/`save2` 的 `map.wbox` 等文件 MD5 与长度核对不变（`save2` 仅 `map.meta` 的载入时间戳由读档刷新，测试结束后已用备份还原核对 `diffs=0`）。

## 历史版本记录

### v1.1.0 变更（2026-12-26）
1. **音频表现层减负（AudioGate）**：4 个纯音频表现层轮询挂时间门，自检核验 `MusicBox.update` 主体零钩子。
2. **原生 Bench 19 子系统分解**：开启原生 Bench 采集（测完 / 退出 / 关档自动恢复原 `bench_enabled`），面板「模组画像」与基准报告列出 19 个原生相位均值。
3. **修复**：`PatchHub` 查找前缀 / 后缀改为跨类回退（音频前缀在 `AudioGate` 而非 `CoreHooks`），回调 `MethodInfo` 为 null 时记失败原因并判失败；`GameBench` 补齐 19 个子系统，主循环合计键改为 `game_total` 下的 `main`（原方向查反导致为 0）；小于 0.1ms 的绝对差不再显示虚高百分比。

### 2026-12-25 早期实测（史钳侧优化前，仅供参考）
- 自检 7/7、Harmony 补丁 11/11（当时版本）。
- 基准存档 `save2`（约 814–867 存活单位、10 城、5 国交战），倍率 `x5`，每阶段 15s + 1.5s 预热：

| 指标 | 原版均值 (A1/A2) | 性能钳 (B) | 变化 |
|---|---:|---:|---:|
| 平均 FPS | 47.8 | 47.7 | -0.2% |
| 平均帧耗时 | 20.56 ms | 20.25 ms | -1.5% |
| 模拟墙钟 / 帧 | 3.76 ms | 3.06 ms | -18.6% |
| 每模拟步耗时 | 3.76 ms | 3.06 ms | -18.7% |

当时画像显示卡顿大头是史钳差分扫描（`ChronicleClawHost.Update()` 窗口累计 12,758ms，最大单次 520.95ms，`DiffEdits` 单次均值 302.6ms）。之后史钳侧已完成差分性能优化（见史钳 0.6.0 说明），因此上面三轮性能钳基准的 A 相帧率回到 ~58–59 FPS。性能钳本身不会去关掉史钳的记录功能。

## 文件触发器（放在 `<游戏根>\OptimizeClaw\` 目录下，模组消费后自删 `.on`）

- `_bench.on`：内容如 `save=save2 seconds=12 speed=x5 quit=0`（`quit=1` 测完自动退出），完成后写 `_bench.done`（首行 `OK ...` 或 `ABORT ...`）以及 `benchmark_report.md` / `benchmark_report.json`。
- `_selftest.on`：立即按当前语言重跑 11 项自检，写 `selftest_report.md` 和 `_selftest.done`。
- `_prof.on`：内容如 `seconds=10`，结束后写 `mod_profile_manual.md`（无 `.done`）。
- `_preset.on`：内容写规范键 `均衡` / `原版基准` / `极限减压`（中英文界面均用这三个键），写 `_preset.done`。
- `_lang.on`：内容写 `zh`（或 `cn` / 其他非 `en` 值归为中文）或 `en`（或 `english`），切换并保存 `language` 到 `config.json`，写 `_lang.done`（内容为当前 `language` 值）；若已跑过自检会自动重跑。
- `_panel.on`：内容写页签下标 `0`–`3`，打开面板切到对应页签并复位滚动位置到顶部（无人值守截图用）。
- `status.json`：每 2 秒原子写入一次实时状态与自检汇总（机器摘要字段保持固定键值，便于脚本解析）。
