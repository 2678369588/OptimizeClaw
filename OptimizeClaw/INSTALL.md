# OptimizeClaw 性能钳 · 安装说明 / Installation

适用于 **OptimizeClaw v1.2.0**（WorldBox 0.51.2 build 719 / NeoModLoader）。本目录说明是压缩包手动安装与从源码编译的说明；在线订阅用户直接在 Steam 创意工坊订阅即可。

Applies to **OptimizeClaw v1.2.0** (WorldBox 0.51.2 build 719 / NeoModLoader). If you subscribe on Steam Workshop, Steam handles installation automatically; use this guide for manual zip installs or source builds.

## 中文

### 前置
- 已安装 [NeoModLoader](https://github.com/WorldBoxOpenMods/ModLoader/releases/latest)（下称 NML），并在游戏设置中开启**实验模式**。
- 无需安装 .NET 运行库；只有自行编译源码才需要 .NET SDK。
- 史钳（ChronicleClaw）**不是前置**：性能钳可独立使用。

### 安装
1. 完全退出游戏。
2. 从 [Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3863130837) 订阅，或从 [GitHub Releases](https://github.com/2678369588/OptimizeClaw/releases/latest) 下载 `OptimizeClaw_v1.2.0.zip` 解压。
3. 把 `OptimizeClaw/` 文件夹放进游戏根目录 `Mods/` 下，确保路径为 `<游戏根>/Mods/OptimizeClaw/`。目录内应有：
   - `OptimizeClaw.dll`
   - `mod.json`
   - `icon.png`
   - `README.md`（压缩包内附带的模组说明）
4. 启动游戏，按 **F10** 或点左侧青色「**性能钳**」按钮打开面板。右上角按钮切换 `English` / `中文`（默认中文，保存在 `OptimizeClaw/config.json`）。

### 数据与卸载
- 配置、自检报告、基准报告与画像报告都在 `<游戏根>/OptimizeClaw/`（不在 `Mods/` 内，Steam 工坊更新不会覆盖你的配置）。
- 卸载：在工坊取消订阅，或关闭游戏后删除 `Mods/OptimizeClaw/`；不会改动任何游戏存档。

### 从源码编译
1. 先装好 NML、开启实验模式并**启动过一次游戏**，让 NML 生成 `worldbox_Data/StreamingAssets/mods/NML/Assembly-CSharp-Publicized.dll`。
2. 编译产物目标为 .NET Framework 4.8（C# 7.3），引用全部来自本机游戏与 NML 目录（Unity `Managed/UnityEngine*.dll`、`Assembly-CSharp-firstpass.dll`、`NeoModLoader.dll`、`Assembly-CSharp-Publicized.dll`、`0Harmony.dll`）。
3. 工程位置在 `<游戏根>` 向上 4 级范围内时，csproj 会自动探测游戏根目录（也可设置环境变量 `WB`）：

```bash
cd OptimizeClaw
dotnet build OptimizeClaw.csproj -c Release
# 或者显式指定游戏根目录（注意末尾斜杠可带可不带）：
dotnet build OptimizeClaw.csproj -c Release -p:WB="E:/path/to/worldbox/"
```

4. 编译输出在 `bin/Release/net48/OptimizeClaw.dll`。把该 DLL 连同 `mod.json` 和 `icon.png` 放进 `<游戏根>/Mods/OptimizeClaw/`。Windows 下直接运行 `build.bat`（或 `build.bat "<游戏根目录>"`）会自动完成编译和复制（README 也会一并复制）。
5. 换 DLL 后必须**完全退出游戏再启动**。

### 常见问题
- **窗口没出现**：确认开启了游戏「实验模式」、NML 正常加载、`Mods/OptimizeClaw/mod.json` 存在，按 F10 试试。
- **自检第 6 项数量和别人不一样**：第 6 项报告的是画像功能在当前已加载的第三方模组里挂接了多少个只读计时方法，模组装得多或少数字都会变（含史钳的测试环境实测为 20 个），这不代表性能优化失效。
- **面板预设键名**：内部预设键固定为 `均衡` / `原版基准` / `极限减压`，不受界面中英文切换影响。

---

## English

### Requirements
- [NeoModLoader](https://github.com/WorldBoxOpenMods/ModLoader/releases/latest) (NML) installed, and **Experimental Mode** enabled in game settings.
- No .NET runtime needed to play; .NET SDK only required to compile from source.
- ChronicleClaw is **not** required. OptimizeClaw runs on its own.

### Install
1. Quit the game completely.
2. Subscribe on [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3863130837), or download `OptimizeClaw_v1.2.0.zip` from [GitHub Releases](https://github.com/2678369588/OptimizeClaw/releases/latest).
3. Put the extracted `OptimizeClaw/` folder into `WorldBox/Mods/` so the path is `Mods/OptimizeClaw/` (containing `OptimizeClaw.dll`, `mod.json`, `icon.png` and `README.md`).
4. Launch the game and press **F10** or click the cyan **性能钳 / OptClaw** button on the left. The top-right button switches between `English` and `中文` (default Chinese, saved in `OptimizeClaw/config.json`).

### Data & uninstall
Config, self-test, benchmark and profiler reports are written to `WorldBox/OptimizeClaw/`, outside `Mods/`, so Workshop updates never overwrite your settings. Uninstall by unsubscribing or deleting `Mods/OptimizeClaw/`. Game saves are never modified.

### Build from source
Requires .NET SDK (target `net48`, C# 7.3) and a local NML install that has launched the game at least once so `Assembly-CSharp-Publicized.dll` exists.

```bash
cd OptimizeClaw
dotnet build OptimizeClaw.csproj -c Release -p:WB="E:/path/to/worldbox/"
```

Output goes to `bin/Release/net48/OptimizeClaw.dll`. Copy it to `Mods/OptimizeClaw/` together with `mod.json` and `icon.png`, or run `build.bat "<game root>"` on Windows to build and deploy in one step. Always fully restart the game after replacing DLLs.
