# NeoEditor

> ADOFAI（A Dance of Fire and Ice）关卡编辑器增强模组 —— 一个把「魔法形状」和「轨道高级编辑器」合并起来的编辑器工具箱。
>
> 作者：**Molizaka**

基于 **UnityModManager + Harmony**，面向当前正式版（r150 / Unity 6.3，Mono 后端）。

---

## 功能

面板分三个页签，全部写入都接入编辑器原生撤销（`Ctrl+Z`）。

### 形状 · 轨道相乘

选中 ≥2 个连续格子后：

- **按 BPM**：整段按目标 BPM 重新排速度事件
- **按倍率**：整段速度 ×N
- **改角度**：拉伸形状本身（改 `angleData`），超过 360° 可选角度校正

可选：轨道方向（内侧 / 外侧，自动补 Twirl）、同格事件顺序（速度在前 / 旋转在前）。

### 形状 · 创建形状

把选中的轨道段旋转复制成 N 边形（可反向），**实时半透明预览**显示将要插入的位置，点「创建形状」才真正写入。

### 高级轨道

- 选区统计（格数 / 拍 / 秒）
- **角度标注**：选中或全部格子显示角度，字号 / 颜色 / 阴影在 UMM 设置页调
- **0–360 滑杆实时旋转**（一次旋转只产生一个撤销点）
- **X / Y 镜像**
- **复制 / 粘贴**：次数、镜像粘贴、连续连接、锚点半透明预览
- 官方 `Ctrl+C` 会同步进模组剪贴板（官方 `Ctrl+V` 不受影响）

### 批量

点场景里的格子 → 勾选该层事件（可跨楼层累积）→ 批量删除，整批只占一个撤销点。

---

## 安装

1. 安装 [UnityModManager](https://www.nexusmods.com/site/mods/21)（0.32.5+）
2. 下载 Release 里的 `NeoEditor.zip`，解压到 `游戏目录/Mods/`
3. 目录结构应为：

```
A Dance of Fire and Ice/
└─ Mods/
   └─ NeoEditor/
      ├─ Info.json
      └─ NeoEditor.dll
```

进游戏后 UMM 里能看到 `NeoEditor`。

---

## 使用

进入关卡编辑器后：

- 右侧出现工具栏（默认位置 `40, 90`，可拖动标题栏，**拖右下角斜纹把手可改大小**）
- `F8` 收起 / 展开；收起后左上角留一个可拖动的「形」按钮，点它展开
- 面板尺寸、角度标注样式、浮动按钮开关都在 **UMM 设置页**

> 与本模组功能重叠的旧模组（`MagicShapeStandalone`、`AdvancedTrackEditor`）请先在 UMM 里关闭，避免两套窗口/预览互相干扰。

---

## 构建

需要 .NET SDK 8+（只用它的 Roslyn 编译器，产物是 .NET Framework 程序集）。**编译需要游戏自带的程序集**，所以无法在 CI 上构建。

```cmd
:: 1) 默认路径（Steam 默认安装位置）
build.cmd

:: 2) 指定游戏目录
build.cmd "D:\Games\A Dance of Fire and Ice"

:: 3) 环境变量
set ADOFAI_DIR=D:\Games\A Dance of Fire and Ice
build.cmd

:: 4) 编译并直接部署到 Mods/NeoEditor
build.cmd "D:\Games\A Dance of Fire and Ice" deploy
```

产物：`bin\NeoEditor.dll`。

也可以用 VS / Rider 打开 `NeoEditor/NeoEditor.csproj`（需 .NET Framework 4.7.2 Developer Pack），把 `GameDir` 改成自己的游戏路径，或设置环境变量 `ADOFAI_DIR`。

---

## 兼容性

| 项目 | 版本 |
|---|---|
| 游戏 | r150（Unity 6000.3.25f1，Mono） |
| UMM | 0.32.5 |
| Harmony | UMM 自带 `0Harmony.dll` |

游戏大版本更新后编辑器内部 API 可能变化，需要重新适配（排查方法见 `docs/PHASE0-RECON.md`）。

---

## 已知限制

- 「创建形状」与「轨道相乘 · 改角度」只支持**角度数据格式**关卡（旧版 `pathData` 关卡会被拒绝）
- 「全部角度」标注上限 800 格，避免大谱面创建过多 TextMesh
- 模板/预设库（`.mspreset`）尚未实现

---

## 目录结构

```
├─ build.cmd              一键编译（Roslyn，不依赖 MSBuild）
├─ NeoEditor/             模组工程
│  ├─ Info.json           UMM 元数据
│  ├─ Main.cs             UMM 入口 / Harmony 初始化 / UMM 设置页
│  ├─ Core/               IEditorModule、模块宿主、选区模型、批量删除
│  ├─ Modules/
│  │  ├─ MagicShape/      轨道相乘 / 创建形状 / 半透明预览
│  │  ├─ TrackAdvanced/   角度标注 / 旋转 / 镜像 / 复制粘贴
│  │  └─ BatchEdit/       批量多选删除
│  ├─ Patches/            Harmony 注入点
│  └─ UI/                 面板外壳 / 主题 / 控件
└─ docs/                  反编译排查记录、设计文档
```

---

## 致谢

- 功能与交互参考了 **启辰** 的两个模组：`MagicShapeStandalone`、`AdvancedTrackEditor`（形状相乘、创建形状、角度标注、滑杆旋转、镜像粘贴等）
- 架构参考 [Sapphire](https://github.com/ADFA-Editor/Sapphire) 的模块化编辑器套件思路
- 感谢 7th Beat Games 的 A Dance of Fire and Ice

## 许可

[MIT](LICENSE)

## 免责声明

本项目是非官方社区模组，与 7th Beat Games 无关。使用前请自行备份正在编辑的谱面。
