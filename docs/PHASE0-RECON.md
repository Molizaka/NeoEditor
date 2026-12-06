# NeoEditor — 阶段 0：反编译排查报告 & dnSpy 清单

> 状态：已完成（只读排查，未修改游戏目录任何文件）
> 日期：2026-12-06
> 排查对象：`E:\steam\steamapps\common\A Dance of Fire and Ice`

---

## 1. 环境基线（实测）

| 项目 | 实测值 | 说明 |
|---|---|---|
| ADOFAI 版本 | **r150**（`Releases.releaseNumber = 150`），`ADOStartup` 打印 `Version r150` | 属于 2.9.x 之后的新版编辑器重构版 |
| Unity | **6000.3.25f1**（Unity 6.3） | UMM 日志：`Unity Engine: 6000.3.251` |
| 脚本后端 | **Mono**（`A Dance of Fire and Ice_Data/Managed/Assembly-CSharp.dll` 可反编译） | 非 IL2CPP，Harmony 直接可用 |
| 模组加载器 | **UMM 0.32.5.0**（`Managed/UnityModManager/`） | 注入成功；`Config.xml` 的 StartingPoint 为 `ADOStartup.Startup:Before` |
| Harmony | **0Harmony.dll**（`Managed/UnityModManager/0Harmony.dll`，2.2MB） | 需要确认其 Harmony 版本号（见 §6 待确认项 T7） |
| 已装模组 | AdofaiTweaks 2.9.2、AdvancedTrackEditor 1.6.1、FXShed、JALib、JipperResourcePack、MagicShapeStandalone | 说明该版本已有 `AdvancedTrackEditor` 一类"批量/高级编辑"模组在跑，可作为兼容性参考 |
| 目标框架 | 游戏为 .NET Framework 4.x（Mono），模组应面向 `net472` / `net48`（UMM 默认） | |

**本次使用的工具链（可在你的机器上复现）**

```bash
# 已安装：ilspycmd 8.2（.NET 6 目标，本机只有 .NET 8 → 用 roll-forward 跑）
DOTNET_ROLL_FORWARD=Major ilspycmd -p -o .analysis/src "…/Managed/Assembly-CSharp.dll"
```

产物（保留在仓库内，供后续阶段 grep，不入库）：

- `.analysis/src/` —— 全量反编译源码，1235 个 `.cs`，约 8 MB
- `.analysis/types_classes.txt` / `types_enums.txt` / `types_ifaces.txt` / `types_structs.txt`

> 建议把 `.analysis/` 写进 `.gitignore`（反编译产物，版权归 7th Beat Games，仅本地排查用）。

---

## 2. 五个待验证技术点的结论（速览）

| # | 原问题 | 结论 |
|---|---|---|
| 1 | 事件/装饰的数据结构、类名 | 统一为 **`ADOFAI.LevelEvent`**；事件与装饰是同一个类，靠 `LevelEvent.info.isDecoration` 区分。存储于 **`ADOFAI.LevelData.levelEvents`（`EventsArray<LevelEvent>`）** 与 **`LevelData.decorations`（`DecorationsArray<LevelEvent>`）**，两者都只是 `List<T>` 的子类 |
| 2 | 选中机制 | 两套独立机制：**floor 选中 = `scnEditor.selectedFloors`（`List<scrFloor>`）**；**装饰选中 = `scnEditor.selectedDecorations`（`List<LevelEvent>`）**。tile 上的普通事件没有"多选"，只有"当前 inspector 展示的单个事件"（`InspectorPanel.selectedEvent` + `cacheEventIndex`） |
| 3 | 刷新/重绘 | 三条路径：`ApplyEventsToFloors()`（事件→楼层组件）、`RemakePath()`（重建楼层，重）、`UpdateDecorationObjects()` / `UpdateDecorationObject(e)`（装饰视觉）。另有 `refreshBgSprites` / `refreshDecSprites` 延迟标记，在 `Update()` 里消费 |
| 4 | 内存存储 & 安全边界 | 纯 `List<T>`，**无字典索引、无 floor→event 映射**；`LevelEvent.floor` 是 int 下标，**依赖 `floors` 与 `floor` 的强一致**。安全边界：任何导致 floor 数量/顺序变化（增删楼层）的操作必须走 `RemakePath()` 并同步平移 `floor` 字段 |
| 5 | Undo/Redo | **整谱快照式**：`scnEditor.SaveState()` 每次都 `levelData.Copy()` 深拷贝整份谱面，压入 `undoStates`（上限 100）。**对外只有一个正确入口：`using (new SaveStateScope(editor)) { … }`**——构造时存快照、`Dispose` 时解锁，嵌套作用域自动合并为 1 个撤销点 |

---

## 3. dnSpy 清单（按优先级）

> 说明：下表"状态"列 —— ✅ = 本次已反编译确认（可直接用）；🟡 = 结构已确认，但**运行期行为**需实测；⬜ = 需你本机用 dnSpy 再确认（多为版本差异/边界细节）。
> 你本机若想复核：dnSpy 打开 `A Dance of Fire and Ice_Data/Managed/Assembly-CSharp.dll`，按"命名空间.类"搜索即可。

### 3.1 编辑器核心类（必须确认）

| P | 目标 | 类型 / 成员 | 结论 | 状态 |
|---|---|---|---|---|
| P0 | 编辑器主控类 | `scnEditor : ADOBase` | 单例 `public static scnEditor instance`；`ADOBase.editor => scnEditor.instance`；`ADOBase.isLevelEditor => editor != null`；`ADOBase.isEditingLevel` | ✅ |
| P0 | 场景判定（禁止非编辑器注入） | `ADOBase.isLevelEditor` / `isScnGame` / `isEditingLevel` | 用 `ADOBase.isLevelEditor` 做总开关即可；`scnEditor.instance` 在 `Awake` 设值，`Start` 里才完成初始化 | ✅ |
| P0 | 初始化完成信号 | `scnEditor.initialized`（`[NonSerialized] public bool`） | 在 `Start()` 末尾附近置 `true`；**`SaveState()` 在 `!initialized` 时直接 return**——过早调用批处理会"没有撤销点" | ✅ |
| P0 | 谱面根对象 | `scnGame : ADOBase`（`scnEditor.customLevel`） | 持有 `LevelData levelData` 与 `scrLevelMaker levelMaker`；`scnGame.events => levelData.levelEvents`、`scnGame.decorations => levelData.decorations` | ✅ |
| P0 | 楼层列表 | `scnEditor.floors => customLevel.levelMaker.listFloors`（`List<scrFloor>`）；`scrLevelMaker.listFloors` | 楼层对象带 `seqID`、`speed`、`entryangle/exitangle`、`isCCW`、`holdLength` 等 | ✅ |
| P1 | 编辑器生命周期钩子 | `scnEditor.Awake` / `Start` / `LoadEditorProperties` / `OnDestroy` | 建议 Harmony Postfix `scnEditor.Start`（此时 `keybindManager`、各 panel 均已就绪）作为模块注册点 | 🟡 |
| P1 | 关卡加载钩子 | `scnGame.LoadLevel(string, out LoadResult)`、`scnGame.RemakePath` | 换谱/重载时清空模组缓存用 | 🟡 |

### 3.2 事件 / 装饰的存储结构与字段（必须确认）

| P | 目标 | 类型 / 成员 | 结论 | 状态 |
|---|---|---|---|---|
| P0 | 谱面数据根 | `ADOFAI.LevelData` | 字段：`string pathData`、`List<float> angleData`、`EventsArray<LevelEvent> levelEvents`、`DecorationsArray<LevelEvent> decorations`、8 个设置事件（`songSettings/levelSettings/trackSettings/backgroundSettings/cameraSettings/miscSettings/eventSettings/decorationSettings`）、`int version` | ✅ |
| P0 | "数组"其实是 List | `EventsArray<T> : List<T>`、`DecorationsArray<T> : List<T>` | `EventsArray` 只 `new` 了 `Add`（无副作用）；**`DecorationsArray.Add/Insert` 会调用 `scnEditor.instance.propertyControlDecorationsList.OnDecorationUpdate()`**（实例为 null 时会 NRE，见风险 R3） | ✅ |
| P0 | 事件/装饰统一类型 | `ADOFAI.LevelEvent` | `public int floor = -1;`（装饰默认 -1）、`LevelEventType eventType`、`protected Dictionary<string,object> data`、`Dictionary<string,bool> disabled`、`LevelEventInfo info`、`bool active/visible/locked`、`bool isFake`、`List<LevelEvent> realEvents`；索引器 `this[string key]`；`Get<T>` / `GetFloat/GetInt/GetString/GetBool` | ✅ |
| P0 | 装饰判定 | `LevelEvent.IsDecoration => info.isDecoration` | 不要用 `eventType == MoveDecorations` 之类硬编码判断 | ✅ |
| P0 | 装饰视觉对象 | `scrDecoration : MonoBehaviour`（子类 `scrVisualDecoration` / `scrTextDecoration` / `scrPrefabDecoration` / `scrObjectDecoration` / `scrParticleDecoration`） | 由 `scrDecorationManager.instance.allDecorations`（`List<scrDecoration>`）管理；`scrDecoration.sourceLevelEvent` 指回数据对象 | ✅ |
| P0 | 数据↔视觉 映射 API | `scrDecorationManager.GetDecoration(LevelEvent)` / `GetDecoration(int index)` / `GetDecorationIndex(LevelEvent)` | 批量改装饰参数后，`scnEditor.UpdateDecorationObject(e)` 内部就是 `allDecorations.Find(d => d.sourceLevelEvent == e)` | ✅ |
| P0 | 属性元数据（批量改参的关键） | `GCS.levelEventsInfo`（`Dictionary<string, LevelEventInfo>`）→ `LevelEventInfo.propertiesInfo`（`Dictionary<string, PropertyInfo>`） | 每个可改字段都有 `PropertyInfo`：`type`（`PropertyType`）、`unit`、`int_min/int_max`、`float_min/float_max`、`value_default`、**`affectsFloors`、`affectsPath`**、`canBeDisabled`、`Validate(...)` | ✅ |
| P0 | 深拷贝（撤销/复制用） | `LevelData.Copy()`、`LevelEvent.Copy()`、`LevelEvent.CopyShallow()` | `Copy()` 会逐条 `Copy()` 事件与装饰；`LevelEvent` 构造函数内部 `new Dictionary<>(data)`，**字典是新的、但字典里的引用型值（如 List、SerializedMinMaxGradient）是共享的** | ✅ |
| P1 | 序列化顺序语义 | `scnGame.ApplyEventsToFloors(...)` | 按 **`levelEvents` 的列表顺序**逐条应用到楼层；同层多事件的相对顺序会影响结果（如 SetSpeed/MoveDecorations） | 🟡 |
| P1 | 伪事件机制 | `LevelEvent.isFake` / `realEvents` / `ApplyPropertiesToRealEvents()` | `SetFilterAdvanced` 等会产生 fake 事件，批量改参时**必须跳过或走 `ApplyPropertiesToRealEvents()`** | 🟡 |
| P2 | 装饰物挂载点 | `LevelEvent.floor` + `relativeTo`（`DecPlacementType.Tile/Global`）、`position` / `positionOffset`、`parallax` | tile 相对装饰的 `floor` 有效；全局装饰 `floor = -1` | ⬜ |

### 3.3 选中机制（必须确认）

| P | 目标 | 类型 / 成员 | 结论 | 状态 |
|---|---|---|---|---|
| P0 | floor 选中 | `scnEditor.selectedFloors : List<scrFloor>` | 公开字段，可直接读；**单选/框选/Shift 多选都走这里** | ✅ |
| P0 | 装饰选中 | `scnEditor.selectedDecorations : List<LevelEvent>` | 注意：元素是**数据对象** `LevelEvent`，不是 `scrDecoration` | ✅ |
| P0 | 多选锚点 | `scnEditor.multiSelectPoint : scrFloor` | 框选起点，批量"从选区扩展"时用 | ✅ |
| P0 | 选中 API | `SelectFloor(scrFloor, bool cameraJump = true)`、`MultiSelectFloors(scrFloor start, scrFloor end, bool setSelectPoint = false)`、`DeselectFloors(bool skipSaving = false)`、`DeselectAllFloors()`（private） | ⚠️ 两者内部都 `using (new SaveStateScope(this, clearRedo:true, dataHasChanged:false))`——**它们不会产生"数据变更"撤销点，但会清 redo 栈**；`SelectFloor` 默认会跳相机 | ✅ |
| P0 | 装饰选中 API | `SelectDecoration(LevelEvent, bool jumpToDecoration = true, bool showPanel = true, bool ignoreDeselection = false, bool ignoreAdjustRect = false)`、`SelectDecoration(int itemIndex, …)`、`DeselectDecoration(LevelEvent)`、`DeselectAllDecorations()` | 会联动 `propertyControlDecorationsList`、`decTransformGizmo`、`decPivot` | ✅ |
| P0 | 选中查询 | `SelectionIsEmpty()`、`SelectionIsSingle()`、`SelectionDecorationIsEmpty()`、`SelectionDecorationIsSingle()` | | ✅ |
| P0 | tile 事件"选中" | `scnEditor.levelEventsPanel : InspectorPanel`（`selectedEventType`、`selectedEvent`、`cacheEventIndex`）、`ShowPanel(LevelEventType, int eventIndex = 0)`、`ShowPanelOfEvent(LevelEvent)`、`ShowTabsForFloor(int floorID)`、`EventNumOfTab(LevelEventType)` | **没有"多选 tile 事件"的概念**——第一版的"批量选事件"只能自建选区（推荐：自建 `HashSet<LevelEvent>` 或按条件查询），UI 用自绘面板 | ✅ |
| P1 | 右键/点击选中入口 | `scnEditor.CycleObjectSelection()`、`HandleMouseActions()` | 了解即可，不建议 patch | ⬜ |
| P2 | 选中高亮渲染 | `ShowSelectedColor(scrFloor, float opacity)`、`ShowSelectedFloorsAsDeselected()`、`ShowDeselectedColor(scrFloor)`、`scrDecorationManager.ShowSelectionBorders(LevelEvent, bool)` | 自建选区若要"看起来像选中"，需要自己驱动这些方法 | ✅ |

### 3.4 刷新 / 重绘的触发方法（必须确认）

| P | 目标 | 类型 / 成员 | 结论 | 状态 |
|---|---|---|---|---|
| P0 | 事件→楼层（轻） | `scnEditor.ApplyEventsToFloors()` → `scnGame.ApplyEventsToFloors(floors)` | 会 **Destroy 并重建每层的 `ffxPlusBase` 组件**、`lm.CalculateSingleFloorAngleLength`、`CalculateFloorEntryTimes`。批量改事件后**调用一次**，不要每条调一次 | ✅ |
| P0 | 重建楼层（重） | `scnEditor.RemakePath(bool applyEventsToFloors = true, bool remakeLevel = true)` → `scnGame.RemakePath` → `scrLevelMaker.MakeLevel()` | 只有 pathData/angleData/tileShape 变化时才需要；内部会重建 `listFloors` | ✅ |
| P0 | 装饰全量刷新 | `scnEditor.UpdateDecorationObjects()` → `scnGame.UpdateDecorationObjects(bool reloadDecorations = true)` → `decManager.ClearDecorations()` + 逐条 `CreateDecoration` | 会**清空重建所有装饰**，重；批量改装饰后调一次 | ✅ |
| P0 | 装饰单条刷新 | `scnEditor.UpdateDecorationObject(LevelEvent e)` | 内部 `scrDecoration.Setup(e, out _)` + `UpdateHitbox()`，轻量，适合逐条改参 | ✅ |
| P0 | 延迟刷新标记 | `scnEditor.refreshBgSprites` / `refreshDecSprites`（private）→ 在 `Update()` 中消费 | 无法直接写；通过 `RemoveEvent` / `AddDecoration` / `ApplyEventsToFloors` 间接触发即可 | ✅ |
| P0 | UI 列表刷新 | `propertyControlEventsList.OnEventsUpdate()`、`propertyControlDecorationsList.OnDecorationUpdate()` / `RefreshItemsList(forceRefreshAll: true)` | 直接改 `levelEvents` 不刷新右侧 UI 会不同步 | ✅ |
| P1 | 路径属性变更后的组合动作 | `PropertyControl.ApplyTileChanges()` | 官方参考实现：`affectsPath` → `RemakePath() + DeselectAllDecorations() + UpdateDecorationObjects()`；`affectsFloors` → `ApplyEventsToFloors()` | ✅ |
| P1 | 文件名/未保存标记 | `scnEditor.unsavedChanges`、`RefreshFilenameText()`（**均为 private**） | 不需要自己处理：`SaveState()` 内部已把 `unsavedChanges` 置 true 并刷新标题 | ✅ |

### 3.5 Undo / Redo 的接入点（必须确认）

| P | 目标 | 类型 / 成员 | 结论 | 状态 |
|---|---|---|---|---|
| P0 | 快照容器 | `scnEditor.undoStates` / `redoStates : List<LevelState>`（公开） | 上限 100，超出 `RemoveAt(0)` | ✅ |
| P0 | 快照内容 | `scnEditor.LevelState`：`LevelData data`、`List<int> selectedFloors`（seqID）、`int[] selectedDecorationIndices`、`int selectedDecorationItemIndex`、`LevelEventType settingsEventType/floorEventType`、`int floorEventTypeIndex` | 只存 seqID 与装饰下标的**整谱快照** | ✅ |
| P0 | 存快照 | `SaveState(bool clearRedo = true, bool dataHasChanged = true)` | `changingState != 0 || !initialized` 时直接 return | ✅ |
| P0 | 重入锁 + RAII | `SaveStateScope : IDisposable`（构造：`SaveState` + `changingState++`；Dispose：`changingState--`） | **批量操作的唯一正确姿势**：整个批处理包在一个 scope 里 = 一个撤销点；scope 内再调 `RemoveEvent` 等内部 scope 会被 `changingState` 挡掉，不会重复存 | ✅ |
| P0 | 撤销/重做 | `Undo()` / `Redo()` / `UndoOrRedo(bool redo)` | 内部恢复 `customLevel.levelData` 后依次 `DeselectFloors → RemakePath → DeselectAllDecorations → UpdateDecorationObjects`，再按 seqID/装饰下标还原选区 | ✅ |
| P1 | 快捷键绑定 | `ADOFAI.Editor.Actions.UndoEditorAction` / `RedoEditorAction`（Ctrl+Z / Ctrl+Shift+Z / Ctrl+Y） | 走 `EditorKeybindManager` | ✅ |
| P2 | 撤销时的副作用 | `UndoOrRedo` 里 `levelEventsPanel.ShowPanel(...)`、`particleEditor.SetEvent(...)` | 若模组面板缓存了 `LevelEvent` 引用，**撤销后必须整体失效重取**（对象已被替换） | 🟡 |

### 3.6 快捷键 / UI 挂载点（最好确认）

| P | 目标 | 类型 / 成员 | 结论 | 状态 |
|---|---|---|---|---|
| P1 | 快捷键管理器 | `ADOFAI.Editor.EditorKeybindManager`（`RegisterKeybind(EditorKeybind, EditorAction)`、`UnregisterKeybind`、`ExecutePressedActions()`） | `scnEditor.keybindManager` 是 **private** 字段 → 需 `AccessTools.FieldRefAccess` 或 Harmony Postfix `RegisterKeybinds` 后反射取 | ✅ |
| P1 | 可扩展点 | `ADOFAI.Editor.Actions.EditorAction`（`public abstract`，`sectionKey`、`Execute(scnEditor)`） | **可以继承**写自己的 Action，注册后自动进入快捷键系统 | ✅ |
| P1 | 快捷键数据结构 | `ADOFAI.Editor.EditorKeybind`（struct：`KeyModifier modifierMask`、`KeyCode key`、`bool ctrlIsCmd`） | 作为 `Dictionary` key，`Equals/GetHashCode` 已实现 | ✅ |
| P1 | 按键分发时机 | `scnEditor.HandleKeyboardActions()` | **输入框获得焦点 / 偏好设置面板打开 / 粒子编辑器打开时全部不派发**（`userIsEditingAnInputField`、`prefsContainer.activeSelf`、`particleEditorContainer.activeSelf`） | ✅ |
| P1 | 快捷键帮助面板 | `scnEditor.shortcutsDictionary : Dictionary<EditorTabKey, List<EditorConstants.EditorKeyShortcut>>`（private）、`EditorConstants.EditorKeyShortcut` | 想让自己的快捷键出现在游戏内"快捷键"面板，需要反射塞数据（可选） | ✅ |
| P1 | UI 挂载 | `scnEditor.levelEditorCanvas`、`scnEditor.OnGUI()`（当前只画 debug 信息） | 两种做法：① 自己 `AddComponent<MonoBehaviour>` + `OnGUI`/UGUI；② Harmony Postfix `scnEditor.OnGUI` | ✅ |
| P2 | 编辑器偏好设置页 | `ADOFAI.Editor.Preferences.EditorPreferencesMenu` / `EditorPreferencesEntry` | 官方偏好面板是否开放注册需确认（第一版先用 UMM 设置页） | ⬜ |

### 3.7 可选（了解即可）

| P | 目标 | 说明 |
|---|---|---|
| P2 | `scnEditor.clipboard : List<object>` / `clipboardContent : ClipboardContent` / `private clipboardIndices` | 官方剪贴板；与我们的批量剪贴板可能冲突，建议**独立实现**，不要复用 |
| P2 | `scnEditor.GetFloorEvents(int floorID, LevelEventType)` / `SearchByComment(string)` | 官方条件查询示例，可借鉴 |
| P2 | `EditorConstants.soloTypes` / `toggleableTypes` / `whitelistedEvents` | 事件互斥/可切换规则，批量添加事件时必须遵守（Hold↔Pause、FreeRoam↔Twirl 互斥，solo 类型同层唯一） |
| P2 | `scnEditor.lockPathEditing` + `whitelistedEvents` | 路径锁定时仅白名单事件可改，批量操作要尊重这个开关 |
| P2 | `LevelEventType` 枚举（71 行） / `LevelEventCategory` | 生成"按类型筛选"下拉用 |

---

## 4. 仍需你确认的点（dnSpy 能看、但我标了 ⬜/🟡 的）

这些不是"猜的类名"，而是**行为/边界**问题，dnSpy 只能给线索，最终要运行期验证：

| # | 问题 | 为什么重要 | 建议验证方式 |
|---|---|---|---|
| T1 | `ApplyEventsToFloors()` 在 `playMode`（试玩中）调用会不会炸？ | 批量操作可能发生在试玩暂停时 | 编辑器里试玩→暂停→调一次，看日志 |
| T2 | 同层多事件的应用顺序是否严格等于 `levelEvents` 顺序？ | 决定"批量复制"插入位置策略 | 造一个同层 SetSpeed×2 的谱面，观察生效值 |
| T3 | `SetFilterAdvanced` 的 `isFake` / `realEvents` 传播规则 | 批量改滤镜参数会漏改或重复改 | dnSpy 看 `ApplyPropertiesToRealEvents()` 调用方 |
| T4 | 装饰 `relativeTo = Tile` 时，`floor` 在增删楼层后如何维护 | 批量复制装饰到别的轨道会错位 | dnSpy 看 `OffsetFloorIDsInEvents(int startFloorID, int offset)` 是否覆盖装饰 |
| T5 | `LevelData.Copy()` 的引用共享范围（List/Color/SerializedMinMaxGradient） | 批量改"数组型"属性可能污染撤销快照 | 改一个 List 属性→撤销→看是否回滚 |
| T6 | `undoStates` 100 份全谱快照的内存占用 | 大谱（万级事件）可能几十 MB/份 | 用大谱面观察内存 |
| T7 | `0Harmony.dll` 的实际版本 | 决定用 Harmony 2 的 `[HarmonyPatch]` 写法还是老 API | dnSpy 打开 `0Harmony.dll` 看 `HarmonyLib.Harmony.VERSION` |
| T8 | 与 `AdvancedTrackEditor` 的冲突面 | 它可能也改 `levelData` / 抢快捷键 | 读它的 `Info.json` 与反编译其入口 |

---

## 5. 对第一版设计的直接影响（阶段 1 前必须接受的约束）

1. **不要自建数据模型**。直接读写 `scnEditor.instance.levelData`，否则与官方 UI/撤销/存档全部脱节。
2. **批量 = 一个 `SaveStateScope` 包住整批**。不要每条事件一个 scope（会生成 N 个撤销点），也不要手动 `SaveState()`（会打断 `changingState` 语义）。
3. **刷新按"属性影响面"分派**（照抄 `PropertyControl.ApplyTileChanges()`）：
   - 改了 `affectsPath` 的属性 → `RemakePath()` + `DeselectAllDecorations()` + `UpdateDecorationObjects()`
   - 改了 `affectsFloors` 的属性 → `ApplyEventsToFloors()`
   - 只改装饰参数 → 逐条 `UpdateDecorationObject(e)` 或整体 `UpdateDecorationObjects()`
4. **"选中事件"必须自建**。官方只有"当前展示的单个事件"，`selectedFloors` 是楼层、`selectedDecorations` 是装饰。第一版建议：
   - 选区模型：`SelectionModel { HashSet<scrFloor> Floors; HashSet<LevelEvent> Events; HashSet<LevelEvent> Decorations; }`
   - 与官方联动：调用 `SelectFloor/MultiSelectFloors/SelectDecoration` 让官方 UI 跟随；自己额外维护 tile 事件集合。
5. **批量复制必须处理 `floor` 下标平移**，且尊重 `soloTypes`/`toggleableTypes` 互斥规则（`AddEventAtSelected` 里的四组互斥检查照抄）。
6. **撤销后所有缓存失效**。`UndoOrRedo` 会整个替换 `customLevel.levelData`，旧的 `LevelEvent` 引用全部作废。
7. **快捷键走 `EditorAction` 子类 + 反射拿 `keybindManager`**，不要自己在 `Update` 里 `Input.GetKeyDown`（会和输入框/面板冲突，官方已经处理好了这些条件）。
8. **UI 独立**：UMM 设置页负责配置与持久化；编辑器内面板自绘（`levelEditorCanvas` 下挂 UGUI 或 `OnGUI`）。

---

## 6. 阶段 1 最小实现路径（"批量删除选中事件"，供你确认后再动手）

**目标**：选区内（多楼层或自建事件集合）按条件批量删除事件/装饰，一次撤销可回滚，编辑器即时刷新。

**改动文件（预案）**

| 文件 | 作用 |
|---|---|
| `NeoEditor/Main.cs` | UMM 入口，`Startup.Load`，初始化 `NeoEditorCore` |
| `NeoEditor/Patches/EditorPatches.cs` | Harmony Postfix `scnEditor.Start` → 标记编辑器就绪、注册模块与快捷键 |
| `NeoEditor/Core/BatchDeleteService.cs` | 纯逻辑：给定 `IEnumerable<LevelEvent>` → 一次 scope 内 `RemoveEvent` 批量删除 |
| `NeoEditor/Modules/BatchDelete/BatchDeleteModule.cs` | `IEditorModule` 实现：UI 与快捷键入口 |

**流程**

```csharp
// 伪代码，注释即注入点说明
if (!ADOBase.isLevelEditor) return;            // 非编辑器场景直接跳过
var editor = scnEditor.instance;
if (editor == null || !editor.initialized) return;

var targets = CollectTargets();                 // 来自自建选区/条件筛选，先物化成 List
targets = targets.Where(e => e != null && editor.levelData.levelEvents.Contains(e)
                          || editor.levelData.decorations.Contains(e)).ToList();
if (targets.Count == 0) return;

using (new SaveStateScope(editor))              // ← 唯一撤销点
{
    editor.RemoveEvents(targets);               // 内部会处理装饰的选中态/面板清理
    editor.ApplyEventsToFloors();               // 事件→楼层组件（装饰由 RemoveEvents 内部刷新）
    editor.propertyControlEventsList?.OnEventsUpdate();
    editor.propertyControlDecorationsList?.RefreshItemsList(forceRefreshAll: true);
    if (editor.decorations.Count == 0) editor.decPivot?.UpdatePivotCrossImage(false);
}
// 注意：unsavedChanges / RefreshFilenameText() 都是 private，
// 但 SaveState() 内部已经置 unsavedChanges = true 并刷新文件名，无需手工处理。
```

**验收（4 条，缺一不可）**

1. 删 1 条 / 删 N 条，`Ctrl+Z` 一次全部回来（不是 N 次）。
2. 删除后楼层 `seqID`、`floors` 数量、`pathData` **不变**（删事件≠删楼层）。
3. 装饰删到 0 时，`decPivot` 十字与右侧列表不残留。
4. 反复 20 次删除+撤销，无异常日志、无内存单调增长（快照 100 上限）。

**风险与回滚**：只读 `levelData` 不改磁盘；崩溃最坏情况是当前未保存谱面丢失 → 见 §7 备份。

---

## 7. 备份与安全（阶段 1+ 执行前）

阶段 0 全程只读，**游戏目录未被修改**。后续阶段的风险仅来自：

1. 模组 DLL 放错位置导致 UMM 启动失败 → 删 `Mods/NeoEditor/` 即可恢复；
2. 批处理 bug 改动内存谱面 → 未保存即丢，**不会**破坏磁盘文件（除非触发自动保存/手动保存）。

建议在动代码前执行一次备份：

```bash
# 1) 备份模组目录（含 UMM 本体，便于整体回滚）
tar -czf "E:/桌面/NeoEditor-backup/Mods-$(date +%Y%m%d).tar.gz" -C "E:/steam/steamapps/common/A Dance of Fire and Ice" Mods

# 2) 备份你正在编辑的谱面工程目录（路径以编辑器"打开"对话框里的实际路径为准）
#    可用 RDEditorUtils.GetCurrentLevelFolderPath() 在运行期打印，或直接复制整个关卡文件夹
```

> 恢复到"干净状态"：删除 `Mods/NeoEditor/` + `Managed/UnityModManager/Params.xml` 里 NeoEditor 相关条目即可。

---

## 8. 下一步（需要你拍板的 3 个决策）

1. **选区模型**：第一版是否接受"楼层多选（官方）+ 事件/装饰按条件筛选（自建）"，而不是"手动点选任意多个 tile 事件"？
2. **UI 形态**：先做 UMM 设置页里的"批量操作面板"（开发快、验证快），还是直接上编辑器内悬浮窗（体验好、成本高）？
3. **快捷键方案**：接受"反射 `scnEditor.keybindManager` + 继承 `EditorAction`"（与官方一致、能进帮助面板），还是"自建轮询 + 自己查 `userIsEditingAnInputField`"（不依赖私有字段、但要复刻官方的一堆前置判断）？
