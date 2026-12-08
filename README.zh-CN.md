# HOZ DragonCreator Tweaker

[English](README.md) | **简体中文**

用于调节 DragonCreator 的 BepInEx 插件。

![插件面板](docs/panel.png)

## 功能

**背景** — 自定义背景：可选择原版天空盒，纯色背景，或者等距柱状全景图（本地文件或 URL，可调节曝光与旋转）。

**光照** — 自定义光照：阴影开关与浓度、阴影距离、主光强度/颜色/方位/俯仰、环境光模式与倍率均可调节

**后处理** — 运行时挂载 Volume：Bloom、色调映射、曝光、对比度、饱和度、暗角。默认关闭，初始值均为中性。

**视图** — 隐藏展示底座，解除相机俯仰死区。

**截图** — 主相机离屏渲染，支持 1×/2×/4× 超采样、透明背景。

## 环境要求

- [DragonCreator](https://dragonita.itch.io/dragon-creator) Windows 版（Unity 2020.3 + URP，Mono 后端）
- [BepInEx 5.4.x](https://github.com/BepInEx/BepInEx) x64 (Mono)

## 安装

1. 将 BepInEx 解包到游戏根目录（与 `DragonCreator.exe` 同级），先运行一次游戏完成初始化。
2. 把 `HozDragonCreatorTweaker.dll` 放到：

   ```
   BepInEx/plugins/HozDragonCreatorTweaker/HozDragonCreatorTweaker.dll
   ```

3. 启动游戏，按 `F1` 以显示/隐藏面板。

## 使用

| 按键 | 功能 |
|---|---|
| `F1` | 显示 / 隐藏面板 |
| `F2` | 截图（当前超采样与透明设置） |
| `F3` | 截图（包含界面） |


## 构建

需要游戏本体（提供 Unity 程序集）与已解包的 BepInEx。

```bash
./build.sh
# 默认读取 ../DragonCreator_071，产物直接写入该游戏的 BepInEx/plugins/HozDragonCreatorTweaker/

GAME_DIR=/path/to/game ./build.sh        # 指定游戏目录
GAME_DIR=/path/to/game OUT_DIR=/tmp/o ./build.sh   # 只编译不安装
```

编译器按以下顺序自动选择：`dotnet` SDK → 仓库或上级目录的 `tools/roslyn/tasks/net472/csc.exe` → 环境变量 `DOTNET_CSC` / `CSC_PATH`。

也可以直接使用 MSBuild：

```bash
dotnet build -c Release -p:GameDir=/path/to/game
```



## 许可

MIT，见 [LICENSE](LICENSE)。本项目与游戏作者 Dragonita 无关，仅供个人学习与本地使用。
