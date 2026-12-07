# Material Preset（材质参数导出 / 导入）

给 Koikatsu 的 **Material Editor**（`KK_MaterialEditor`）加一个「导出参数 / 导入参数」的窗口：
把当前选中材质的着色器参数存成 `json` 或 `txt`，发给别人就能一键套用。**贴图本体不导出**，只带着色器名、数值参数和贴图的 UV 缩放 / 偏移。

导出文件写在 `游戏根目录/UserData/MaterialPreset/`（子目录名可在 F1 配置里改）。

## 功能

- 跟随 Material Editor 面板**当前选中的材质**，不需要自己再选一遍
- 导出时弹出小窗口写**备注**（可留空），备注会一起写进文件
- 两种格式：
  - `json` — 完整、给程序读
  - `txt` — 一段 `键 = 值`，可以直接记事本改
- 文件列表一键**导入**到当前材质、**删除**、**打开文件夹**
- 窗口里的「帮助 / 用法」按钮写着完整步骤（导出按钮不可用时也会直接说明原因）
- 只拖标题栏移动窗口，鼠标压在窗口上时不会带动下面的模型 / 视角
- 窗口 436×640、深色细边框皮肤与 HotReload 一致；上方是预设列表（占满），下面依次是当前材质、操作按钮、导出目录
- 窗口底色是自绘的不透明深色（默认 IMGUI 皮肤是半透明的，会透出后面的人）；右上角 `-` 最小化成一条标题栏、`x` 关闭
- 导入时若文件里的着色器和当前材质不同，会先切换着色器再写参数

## 安装

1. 前置：Material Editor —— KK 是 `KK_MaterialEditor.dll`，KKS 是 `KKS_MaterialEditor.dll`（3.5.0.2 / 3.7.0.0 / 5.0 都识别，程序集名不写死）
2. 把 `KK_MaterialPreset.dll` 放进 `BepInEx/plugins/`（KKS 放到 `KoikatsuSunshine/BepInEx/plugins/`）
3. 启动游戏，按 **Ctrl + F9** 打开窗口（热键可在配置里改）

## 使用

1. 在 Maker / Studio 里打开 Material Editor，点开要分享的那个材质
2. `Ctrl + F9`，窗口顶部会显示材质名和着色器名
3. 点「导出…」→ 填备注（可空）→ 点「导出 JSON」或「导出 TXT」
4. 把 `UserData/MaterialPreset/` 里的文件发给对方
5. 对方把它放进自己的同名目录，打开 Material Editor 选中目标材质，点「刷新列表」→「导入」

## 文件格式

`json`：

```json
{
  "format": "KK_MaterialPreset",
  "version": 1,
  "shader": "StockingsPBR",
  "material": "cf_m_panst_02",
  "renderQueue": 3000,
  "note": "黑丝 0.35 薄款",
  "created": "2026-12-07 21:30:00",
  "floats": { "_Alpha": 0.35, "_Solidness": 0.35 },
  "colors": { "_Color": [0.2, 0.2, 0.22, 1] },
  "textures": { "_MainTex": [1, 1, 0, 0] }
}
```

`txt`：

```
# KK_MaterialPreset v1
# shader: StockingsPBR
# material: cf_m_panst_02
# note: 黑丝 0.35 薄款

[floats]
_Alpha = 0.35
_Solidness = 0.35

[colors]
_Color = 0.2, 0.2, 0.22, 1

[textures]
_MainTex = 1, 1, 0, 0
```

`textures` 里的四个数是 `scaleX, scaleY, offsetX, offsetY`，只是 UV 参数，不含贴图。

## 常见问题

- **拖窗口会带着下面的人 / 视角一起动**：0.1.2 起用 Harmony 把 `UnityEngine.Input` 的 `mousePosition` / `GetMouseButton*` / `GetAxis*` / `mouseScrollDelta` 在「鼠标压在窗口上或正在拖标题栏」时冻结掉。捏人界面和 Studio 旋转模型是直接读 `Input` 的，光屏蔽 `EventSystem` 不够（0.1.1 的做法无效）。窗口只能拖标题栏，鼠标移出窗口立刻恢复。
- **点「打开文件夹」没打开导出目录**：0.1.1 起改成让 shell 直接打开 `UserData/MaterialPreset/`（之前 `explorer.exe` 的引号参数在 Mono 下会被二次转义）。窗口里显示的「导出目录」就是实际导出位置。
- **「导出…」按钮是灰的**：说明 Material Editor 里还没有选中材质。窗口会直说这一点，点「帮助 / 用法」能看到完整步骤。
- **换了 Material Editor 5.0（RX22 等整合包）**：5.0 把选中材质从 `MaterialEditorUI.SelectedMaterial` 静态字段挪到了 `MaterialEditorUI.Session.SelectedMaterials`，写回接口也从 UI 搬到 `MaterialEditService`。0.2.5 起三套内部结构都能识别，同一份 DLL 可以通吃 3.5 / 3.7 / 5.0。
- **KKS 版（`KKS_MaterialEditor.dll` 3.7）**：程序集名和 KK 不同，选中材质在静态 `SelectedMaterials` 列表里，真正实现写回的是 `MEMaker` / `MEStudio`（BepInEx 插件，按进程加载），UI 实例从 BepInEx `Chainloader.PluginInfos` 取。DLL 不需要单独编一份，直接放进 KKS 的 `BepInEx/plugins/` 即可。

## 已知限制

- **贴图不导出**：文件里没有图片，导入后目标材质仍使用它自己的贴图。想要的“整体效果”需要对方也有同一套贴图（比如同一个 zipmod）。
- 参数列表来自 Material Editor 的 shader 面板定义（zipmod 的 `manifest.xml`）。**没有面板定义的自定义着色器导不出参数**。
- 导入尽量走 Material Editor 自己的写入接口（这样参数能随角色卡保存）；如果那个接口在当前版本不可用，会退化成直接改材质，**能立刻看到效果但不进角色卡数据**，需要再在面板里手动确认一次。
- 只处理数值参数（float / color / 贴图 UV），不处理渲染器开关、材质复制等其它 Material Editor 功能。

## 构建

```powershell
powershell -ExecutionPolicy Bypass -File tools/build.ps1 -Deploy
```

默认从 `E:\game\GDAkk\Koikatu` 取 `Koikatu_Data\Managed` 与 `BepInEx\core` 的引用，产物在 `dist/KK_MaterialPreset.dll`，
加 `-Deploy` 会备份并复制到 `BepInEx/plugins/`。
