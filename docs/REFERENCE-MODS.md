# 参考模组分析与合并方案

> 目标：NeoEditor = **MagicShapeStandalone 2.2.0** + **AdvancedTrackEditor 1.6.1** 的结合（作者均为「启辰」），中文界面。
> 本文记录两个模组各自做了什么、怎么做的、以及 NeoEditor 如何合并。

---

## 1. 两个参考模组的功能清单

### 1.1 MagicShapeStandalone 2.2.0（`Mods/MagicShapeStandalone`）

| 功能 | 行为 |
|---|---|
| **轨道相乘** | 选中 ≥2 个连续格子后，按三种模式重写选区内的速度事件：① 按目标 BPM ② 按倍率 ③ 改角度（拉伸形状，改 `angleData`/`pathData`）。可指定方向（内侧/外侧，自动加 Twirl）、同格事件顺序（速度在前/旋转在前）、>360° 时自动插入 Pause + 角度校正 |
| **创建形状** | 读取起止格，把该段轨道旋转复制 N-1 次拼接成 N 边形（可反向），带**半透明临时轨道预览** |
| **预设库** | 保存当前选区形状 + 速度/旋转/位置等事件为 `.mspreset`（JSON），按相对格号插入；可复制文件分享 |
| **浮动按钮** | 编辑器内一个可拖动的「形」图标（`Magic.png`），点击开/关窗口 |
| **输入保护** | 模组输入框获得焦点时，编辑器数字输入 / 退格 / 删除全部暂停 |

实现要点（反编译确认）：

- `MagicShapeCore.Multiply(...)` / `CreateShape(...)`：纯数据操作，`SaveState` 后写 `levelData`，最后 `RemakePath(true, true)`。
- `PreviewManager`：创建临时 `scrFloor` 作为预览，用 4 个补丁（`PreviewEditorAwake` / `PreviewMakeLevel` / `PreviewPlay` / `PreviewEditMode`）在重建、播放、切换时清理。
- `PopupBehaviour`（1257 行）：整套自绘 UI（圆角深色 + 金色强调 + 运行时绘制线性图标）。
- 输入保护：给模组的 UGUI `InputField` 挂 `ModInputMarker`，再 **Postfix `scnEditor.get_userIsEditingAnInputField`**，让官方逻辑以为"正在输入"。
- 反射调用 private `SaveState(bool,bool)` 与 private 字段 `unsavedChanges`。

### 1.2 AdvancedTrackEditor 1.6.1（`Mods/AdvancedTrackEditor-1.6.1`）

| 功能 | 行为 |
|---|---|
| 选区信息 | 显示选中轨道数量与时长 |
| **角度标注** | 在格子上显示角度（选中/全部），字号、颜色、投影可配 |
| **实时旋转** | 0–360° 滑杆，实时旋转选中轨道（正角度 = 顺时针） |
| **镜像** | 沿 X / Y 轴镜像选中轨道 |
| **复制粘贴** | 独立于官方的剪贴板：可单独选镜像轴与"连续连接"模式；锚点半透明预览；批量粘贴、镜像粘贴 |
| 与官方协同 | 官方 `Ctrl+C` 时同步更新模组剪贴板（Postfix `scnEditor.MultiCopyFloors`），官方 `Ctrl+V` 不受影响 |

实现要点：

- `EditorWindow`（1265 行）自绘 UI；`TrackPastePreview` 做半透明预览；`DragHandle` 做可拖动标题；`OfficialCopyPatch` 只监听复制。
- 写操作同样走 `SaveState` → 进撤销栈；同样用 `get_userIsEditingAnInputField` Postfix 做输入保护。

---

## 2. 两者的共性（决定了 NeoEditor 的骨架）

1. **都是"选区 → 变换 → 写回 `levelData` → 重建"**：核心 API 完全一致
   （`selectedFloors` / `levelData.angleData` / `levelData.levelEvents` / `scnEditor.RemakePath` / `SaveState`）。
2. **都需要"输入框焦点保护"**，且都用同一个官方属性补丁。
3. **都需要半透明预览**（临时 `scrFloor`）。
4. **都需要一个可拖动的编辑器内窗口**。

→ 这四点正是 NeoEditor 的公共层，功能本身是模块。

---

## 3. NeoEditor 的合并架构

```
NeoEditor/
├─ Core/
│  ├─ Module.cs            IEditorModule + L（中英双语）
│  ├─ ModuleHost.cs        模块注册 + 页签
│  ├─ EditorSelection.cs   事件多选模型（批量模块用）
│  └─ BatchDelete.cs       批量删除（批量模块用）
├─ Modules/
│  ├─ MagicShape/          形状模块  ← MagicShapeStandalone
│  │  ├─ ShapeOperations.cs  轨道相乘 / 创建形状（重写版，见 §4）
│  │  └─ MagicShapeModule.cs 中文 UI
│  └─ BatchEdit/           批量模块  ← 阶段 1 已有
│     └─ BatchEditModule.cs
├─ Patches/
│  └─ EditorPatches.cs     5 个注入点
└─ UI/
   ├─ PanelWindow.cs       窗口外壳（页签 + 状态栏 + 热键）
   ├─ UITheme.cs           运行时圆角纹理 + 系统中文字体
   └─ UiKit.cs             分段选择器 / 输入框 / 分割线
```

页签：**形状**（轨道相乘 / 创建形状）、**批量**（多选事件 → 删除）。
后续新增模块只需 `IEditorModule` + `ModuleHost.Register`，不改外壳。

---

## 4. 与参考实现的三处有意差异

| 点 | 参考实现 | NeoEditor | 原因 |
|---|---|---|---|
| 撤销 | 反射调 private `SaveState(bool,bool)` + 反射写 `unsavedChanges` | `using (new SaveStateScope(editor))` | `SaveStateScope` 是官方公开的 RAII 包装，内部同一套逻辑，且 `SaveState` 已自动置脏 |
| 速度事件枚举 | 写入 `MultiplyType.Bpm`（自定义枚举） | 写入游戏自己的 `SpeedType.Bpm` | 游戏侧是 `(SpeedType)obj` 强转，装箱类型不同会抛 `InvalidCastException`；用官方枚举更稳 |
| 角度校正 | 写入 `int` | 写入 `AngleCorrectionDirection` 枚举 | 同上，游戏侧 `TryGetAndSet<AngleCorrectionDirection>` |
| 预览格子 | 只设颜色/排序，未处理碰撞体 | 额外**关闭预览格子的 Collider2D** | 假格子不在 `listFloors` 里，被鼠标拾取会让官方选中逻辑拿到脏数据 |

算法本身（`GetAngle` / `GetAngleLength` / `FixAngle` / `EventFloor` / 方向补偿 / 超过 360° 的 Pause 处理）与原实现一致，已在 `ShapeOperations.cs` 中逐行对照移植。

---

## 4.1 预览系统（已移植）

`Modules/MagicShape/ShapePreview.cs` 对应 `PreviewManager`，行为一致：

- 用 `scrLevelMaker.meshFloor` 预制体按"创建形状"的数学逐个实例化假 `scrFloor`（父节点 `NeoEditorPreview`）；
- 颜色 `(1,1,1,0.42)`、隐藏编辑器格号、`SetSortingOrder` 递减；
- 0.12s 节流的签名比对（格数/起止/顶点/反向/tileSize/选区几何）决定是否重画；
- 4 个清理补丁：`scnEditor.Awake`（清残留）、`scrLevelMaker.MakeLevel`（重建后重画）、`scnEditor.Play`（试玩前清）、`scnEditor.SwitchToEditMode`（恢复可预览）；
- 面板隐藏 / 切到"轨道相乘"页 / 关闭编辑器 / 禁用模组 → 立即 `Disable()`。

差异只有一处：额外关闭假格子的 `Collider2D`（见 §4 表格）。

---

## 5. 当前完成度

| 能力 | 状态 |
|---|---|
| 轨道相乘（BPM / 倍率 / 改角度、方向、事件顺序、角度校正） | ✅ 已实现，待实机验证 |
| 创建形状（N 边、反向、起止格自动跟随选区） | ✅ 已实现 |
| **实时半透明轨道预览** | ✅ 已实现（移植 PreviewManager） |
| 中文 UI + 英文兜底（UMM 里可切） | ✅ |
| 输入框焦点保护 | ✅（`get_userIsEditingAnInputField` Postfix + 键盘补丁双保险） |
| 批量多选事件 → 删除 | ✅（阶段 1 能力，已并入模块） |
| 预设库（.mspreset） | ⬜ 下一步 |
| ATE：角度标注 / 滑杆旋转 / X-Y 镜像 / 复制粘贴预览 | ⬜ 下一步（模块 `TrackAdvanced`） |

---

## 6. 共存注意（重要）

三个模组都做"编辑器内窗口 + 选区变换"，同时开启会：

- 出现多个窗口/按钮；
- 同时 Postfix `get_userIsEditingAnInputField`（Harmony 允许多个 Postfix，不冲突，但逻辑叠加）；
- 对同一份 `levelData` 反复 `RemakePath`，容易互相打断选区。

**测试 NeoEditor 时请先在 UMM 里关闭 `MagicShapeStandalone` 与 `AdvancedTrackEditor`**（不需要删除文件夹）。验证完成后再决定是否彻底替换。
