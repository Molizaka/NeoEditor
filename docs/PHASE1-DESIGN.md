# 阶段 1 设计说明：批量删除选中事件

> 目标：验证「补丁注入点正确 / 选中数据可读取 / 批量删除后编辑器正常刷新 / 撤销可整批回滚」四件事。
> 依据：[阶段 0 排查报告](PHASE0-RECON.md) 已确认的 API（r150 / Unity 6000.3.25f1）。

---

## 1. 为什么这样设计（3 个关键取舍）

### 1.1 为什么不做「自己写鼠标拾取」

需求是"手动点选任意多个 tile 事件"。dnSpy 确认：官方 `EventIndicator`（层上的事件小图标）**只对当前选中的单个楼层实例化**，且每次 `SelectFloor` 都会被 `DestroyEventIndicators()` 全部销毁重建 —— 想直接点图标跨楼层多选，就得自己重造一套指示器 + 射线拾取，等于跟官方 UI 打架。

采用的做法：**复用官方"点击选中楼层"**，面板把该层事件列出来供勾选，选区跨楼层累积。

好处：零鼠标补丁、零场景遍历、不与官方选中逻辑冲突。代价：多一次"点列表"的动作（阶段 2 可加"点格子即全选该层某类型"来减少点击）。

### 1.2 为什么用 IMGUI 而不是 UGUI

- UMM 自己的设置界面就是 IMGUI，绘制层级天然在游戏 UGUI 之上，不需要建 Canvas / 拿 TMP 字体资源；
- IMGUI 自带控件布局，阶段 1 只要列表 + 按钮，代码量最小；
- 成本：样式朴素（已用运行时生成的圆角纹理 + 系统中文字体补齐观感）。

### 1.3 为什么要拦鼠标 / 拦滚轮

`scnEditor.HandleMouseActions` 里的"点穿"判断只有 `EventSystem.current.IsPointerOverGameObject()`，**IMGUI 不属于 EventSystem**，所以不拦的话点面板会同时选中场景格子、拖动相机。滚轮同理（`ZoomCamera` 只被滚轮调用）。

---

## 2. 改动文件

| 文件 | 职责 | 备注 |
|---|---|---|
| `NeoEditor/Info.json` | UMM 元数据 | `EntryMethod = NeoEditor.Main.Load` |
| `NeoEditor/Main.cs` | UMM 入口、`Harmony.PatchAll`、UMM 设置页 | 加载时**不碰游戏对象**，只打补丁 |
| `NeoEditor/Settings.cs` | 面板位置/尺寸/热键/是否列装饰 | 存 `Mods/NeoEditor/Settings.xml` |
| `NeoEditor/Patches/EditorPatches.cs` | 3 个注入点 | 见 §3 |
| `NeoEditor/Core/EditorSelection.cs` | 自建事件多选模型 | 用 `levelData` 引用相等性做失效检测 |
| `NeoEditor/Core/BatchDelete.cs` | 批量删除核心 | 单个 `SaveStateScope` = 单个撤销点 |
| `NeoEditor/UI/PanelWindow.cs` | 悬浮面板 | 0.25s 节流刷新，异常自动隐藏 |
| `NeoEditor/UI/PanelHost.cs` | 面板宿主 | GO 不 `DontDestroyOnLoad`，随场景销毁 |
| `NeoEditor/UI/UITheme.cs` | 运行时纹理 + 系统中文字体 | 不改全局 `GUI.skin` |
| `NeoEditor/Utils/Log.cs` | 日志 | 全部走 `modEntry.Logger`，无 `Console.WriteLine` |

---

## 3. Harmony 注入点（为什么是这三个）

### 3.1 `scnEditor.Start` — Postfix（挂载面板）

- `scnEditor.Start` 是 `private void`（反编译行 1651），此处 `levelEventsPanel` / `propertyControl*` / `decPivot` / `keybindManager` 全部就绪，且 `scnEditor.instance` 已赋值（`Awake`）。
- 为什么不挂 `Awake`：`Start` 之后 `customLevel = scnGame.instance` 才赋值，`Awake` 阶段读 `levelData` 会 NRE。
- 为什么不在 `Main.Load` 里挂：模组在 `ADOStartup.Startup` 之前加载，那时还没有编辑器场景。

### 3.2 `scnEditor.HandleMouseActions` — Prefix（面板区域内的鼠标屏蔽）

- 每帧在 `Update()` 里调用一次，且仅 `!playMode`（反编译行 2500）。
- `Prefix` 返回 `false` 时整个方法跳过 —— 只跳过"场景交互"，不影响任何其他逻辑。
- 判定用 `Input.mousePosition` 换算到 GUI 坐标与面板矩形求交（在 `Update` 中计算，避免 `Event.current` 在 Layout 事件里不可靠）。

### 3.3 `scnEditor.ZoomCamera` — Prefix（面板内滚轮不缩放镜头）

- 全工程只有滚轮路径调用它（反编译行 2447），键盘缩放走的是 `ZoomInUI/ZoomOutUI`（改 CanvasScaler），不受影响。

三个 Prefix 都有一行 `if (!Main.Enabled) return true;`，UMM 里关掉模组即刻失效。

---

## 4. 撤销语义（最容易写错的地方）

```csharp
using (new SaveStateScope(editor))   // ← 构造时 SaveState()：整份 LevelData.Copy() 入 undoStates
{
    editor.RemoveEvents(list);       // 内部还会 new SaveStateScope → SaveState() 因 changingState!=0 直接 return
    editor.ApplyEventsToFloors();
}
```

- `SaveStateScope` 构造：`SaveState()` + `changingState++`；`Dispose`：`changingState--`（反编译 `SaveStateScope.cs`）。
- `SaveState()` 在 `changingState != 0 || !initialized` 时直接 return → **嵌套作用域自动合并**。
- 因此：**外层包一个 scope，整批 = 1 个撤销点**；如果不包，`RemoveEvents` 内部那一个 scope 也只是 1 个点（它自己就带），但会和后续刷新拆分，且删除装饰时逐条 `RemoveEvent` 会产生多个点。

> 结论：批量操作**必须**自己开外层 scope，且**不要**在循环里开。

---

## 5. 刷新调用矩阵（照抄官方 `PropertyControl.ApplyTileChanges` 的分派）

| 改了什么 | 必须调用 | 代价 |
|---|---|---|
| 事件增删 / 参数（`affectsFloors`） | `editor.ApplyEventsToFloors()` | 重建每层 ffx 组件，中等 |
| 装饰参数 | `editor.UpdateDecorationObject(e)` 或整批 `UpdateDecorationObjects()` | 单条轻 / 全量重 |
| 路径、角度、tileShape（`affectsPath`） | `editor.RemakePath()` + `DeselectAllDecorations()` + `UpdateDecorationObjects()` | 重建楼层，很重 |
| 右侧列表 | `propertyControlEventsList.OnEventsUpdate()` / `propertyControlDecorationsList.OnDecorationUpdate()` | 仅置"延迟刷新"标记 |
| 事件指示器 | `editor.ShowEventIndicators(selectedFloors[0])` | 重建当前层小图标 |

阶段 1 只做删除：`ApplyEventsToFloors()` 一次 + 两个列表标记 + 指示器重建。

---

## 6. 选区失效处理

`scnEditor.UndoOrRedo` 会 `customLevel.levelData = levelState.data`（整份替换），旧 `LevelEvent` 引用全部作废。

处理方式：

- `EditorSelection.Sync(editor)` 比较 `levelData` 引用，变了就**清空选区**；
- 每 0.25s 做一次，顺便剔除已被官方 UI 删掉的条目（仅在选区非空时才构建 `HashSet` 做剔除，避免每帧分配）。

---

## 7. 验收清单（实机）

进编辑器后按顺序做：

1. **面板出现**：右侧出现"NeoEditor · 批量事件"，F8 可隐藏/显示，能拖动标题栏，位置重启后保留。
2. **候选正确**：点第 5 格 → "本层事件"数量 = 该格事件数（可与官方右侧面板对照）。
3. **跨层累积**：勾 2 条 → 点第 12 格 → 再勾 2 条 → "已选 4 条"。
4. **删除生效**：点红色按钮 → 4 条消失，楼层上的效果同步消失，官方右侧列表也更新。
5. **撤销原子性**：`Ctrl+Z` **一次** → 4 条全部回来（不是 4 次）。
6. **不动路径**：`floors` 数量、`pathData`、格子编号都不变。
7. **不点穿**：鼠标在面板上点击/滚动时，场景不选格、不拖相机、不缩放。
8. **装饰删除**：勾上带"\[装饰]"的条目删除 → 装饰消失，删到 0 条时左下角装饰十字消失。
9. **试玩安全**：点播放后按 F8 面板不出现（自动隐藏），退出试玩恢复正常。

任一步不符合 → 看 `A Dance of Fire and Ice_Data/Managed/UnityModManager/Log.txt` 里 `[NeoEditor]` 开头的行。

---

## 8. 已知限制（阶段 1 有意为之）

- 只能删，不能改参数（阶段 2）。
- 没有"已保存的批量参数"（阶段 4）。
- 事件多选是自建集合，**不会**让官方右侧 inspector 高亮这些事件（官方没有多选概念）。
- 快捷键只有面板显隐 F8（自建轮询 + `userIsEditingAnInputField` 判断）；自定义操作快捷键留到阶段 4 走 `EditorAction`。
- 面板样式是 IMGUI，和游戏 UGUI 风格不完全一致（阶段 4 可换 UGUI）。

---

## 9. 与后续阶段的衔接

- 阶段 2：在 `Core/` 增加 `ExpressionEvaluator`，`BatchDelete` 旁边加 `BatchModify`，共用 `EditorSelection`；面板加输入框（注意：一旦有文本输入，必须处理 IMGUI 输入焦点与编辑器快捷键冲突 —— 到时把 `HandleKeyboardActions` 也加一个"面板正在输入"的 Prefix）。
- 阶段 3：把 `BatchDelete` 收进 `Modules/BatchDelete/`，抽象 `IEditorModule { void OnEditorStart(scnEditor); void OnGUI(); }`，面板改成遍历模块。
- 阶段 4：用 `AccessTools.FieldRefAccess<scnEditor, EditorKeybindManager>("keybindManager")` + 继承 `EditorAction` 注册官方快捷键（能进游戏内快捷键帮助面板），替换当前的自建热键轮询。
