# Material Preset（材质参数导出 / 导入）

给 Koikatsu 的 **Material Editor**（`KK_MaterialEditor`）加一个「导出参数 / 导入参数」的窗口：
把当前选中材质的着色器参数存成 `json` 或 `txt`，发给别人就能一键套用。**贴图本体不导出**，只带着色器名、数值参数和贴图的 UV 缩放 / 偏移。

导出文件写在 `游戏根目录/UserData/MaterialPreset/`（子目录名可在 F1 配置里改）。

## 功能

- 跟随 Material Editor 面板**当前选中的材质**，不需要自己再选一遍
- 导出时弹出小窗口写**备注**（可留空），备注会一起写进文件
- 三种导出：
  - `zip` 包 — **参数 + 贴图一起打包**，对方导入后整套效果直接复制，不需要同一套 zipmod
  - `json` — 完整、给程序读（只带参数）
  - `txt` — 一段 `键 = 值`，可以直接记事本改
- 文件列表一键**导入**到当前材质、**删除**、**打开文件夹**
- 窗口里的「帮助 / 用法」按钮写着完整步骤（导出按钮不可用时也会直接说明原因）
- 只拖标题栏移动窗口，鼠标压在窗口上时不会带动下面的模型 / 视角
- 窗口 460×660，深色圆角面板参考 Yuppi.Ui 配色（浅蓝紫强调色）；上方是预设列表，下面依次是当前材质、操作按钮、导出目录
- 窗口左上角的「中 / EN」按钮切换简体中文 / English，选择会写进配置；界面文本已屏蔽 XUnity.AutoTranslator，不会被它自动翻回中文
- 窗口底色是自绘的不透明深色（默认 IMGUI 皮肤是半透明的，会透出后面的人）；右上角 `-` 最小化成一条标题栏、`x` 关闭
- 导入时若文件里的着色器和当前材质不同，会先切换着色器再写参数

## 安装

1. 前置：Material Editor —— KK 是 `KK_MaterialEditor.dll`，KKS 是 `KKS_MaterialEditor.dll`（3.5.0.2 / 3.7.0.0 / 5.0 都识别，程序集名不写死）
2. 把 `KK_MaterialPreset.dll` 放进 `BepInEx/plugins/`（KKS 放到 `KoikatsuSunshine/BepInEx/plugins/`）
3. 启动游戏，按 **Ctrl + F9** 打开窗口（热键可在配置里改）

## 使用

1. 在 Maker / Studio 里打开 Material Editor，点开要分享的那个材质
2. `Ctrl + F9`，窗口顶部会显示材质名和着色器名
3. 点「导出…」→ 填备注（可空）→ 选导出方式：
   - 「导出包（参数 + 贴图）」：连贴图一起打成 `.zip`，对方不用有同一套 zipmod
   - 「导出 JSON」/「导出 TXT」：只带参数
4. 把 `UserData/MaterialPreset/` 里的文件发给对方
5. 对方把它放进自己的同名目录，打开 Material Editor 选中目标材质，点「刷新列表」→「导入」（zip 包会连贴图一起写回）

## 文件格式

`json`：

```json
{
  "format": "KK_MaterialPreset",
  "version": 2,
  "shader": "StockingsPBR",
  "material": "cf_m_panst_02",
  "renderQueue": 3000,
  "note": "黑丝 0.35 薄款",
  "created": "2026-12-07 21:30:00",
  "floats": { "_Alpha": 0.35, "_Solidness": 0.35 },
  "colors": { "_Color": [0.2, 0.2, 0.22, 1] },
  "textures": { "_MainTex": [1, 1, 0, 0] },
  "textureFiles": { "_MainTex": "textures/MainTex_0.png" }
}
```

`txt`：

```
# KK_MaterialPreset v2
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

`.zip` 导出包的内部结构：

```
preset.json          # 和上面的 json 一样，含 textureFiles
textures/
  MainTex_0.png      # 贴图 PNG，按“属性名_序号”命名
readme.txt           # 包里写了 shader / material / 备注
```

`preset.json` 里的 `"textureFiles": { "_MainTex": "textures/MainTex_0.png" }` 指明哪张贴图对应哪个属性；导入时按这个映射写回。包是标准 zip（store 模式，不压缩），资源管理器 / 7-Zip 都能直接解开看。

## 常见问题

- **拖窗口会带着下面的人 / 视角一起动**：0.1.2 起用 Harmony 把 `UnityEngine.Input` 的 `mousePosition` / `GetMouseButton*` / `GetAxis*` / `mouseScrollDelta` 在「鼠标压在窗口上或正在拖标题栏」时冻结掉。捏人界面和 Studio 旋转模型是直接读 `Input` 的，光屏蔽 `EventSystem` 不够（0.1.1 的做法无效）。窗口只能拖标题栏，鼠标移出窗口立刻恢复。
- **点「打开文件夹」没打开导出目录**：0.1.1 起改成让 shell 直接打开 `UserData/MaterialPreset/`（之前 `explorer.exe` 的引号参数在 Mono 下会被二次转义）。窗口里显示的「导出目录」就是实际导出位置。
- **「导出…」按钮是灰的**：说明 Material Editor 里还没有选中材质。窗口会直说这一点，点「帮助 / 用法」能看到完整步骤。
- **导入 zip 后贴图没变 / 没进角色卡**：0.3.2 起贴图会先解压到 `UserData/MaterialPreset/.cache/`，导入后保留 1 分钟再删（Material Editor 的贴图接口要等下一次 Update 才读文件，0.3.0 / 0.3.1 导入完立刻删临时目录，接口读不到文件就静默失败，这是主贴图恢复不了的原因）。插件启动时也会把上次残留的 `.cache` 整个清空。同时每张贴图也会直接写一次材质，保证画面立刻恢复。`output_log.txt` 里会逐个打印 `import texture 属性名 (包内路径) panel=True/False direct=True/False`——`panel=False` 表示面板接口没生效，刷新面板后贴图可能被刷回去，这时把这段日志发出来更容易定位。
- **导出包里没有贴图**：看日志里有没有 `shader xxx 没有面板定义，导出包里不会带贴图`，或者 `导出贴图失败 ...`。前者说明这个着色器在 Material Editor 里没有贴图属性定义（zipmod 的 `manifest.xml` 缺项），后者是贴图本身读不出来。
- **换了 Material Editor 5.0（RX22 等整合包）**：5.0 把选中材质从 `MaterialEditorUI.SelectedMaterial` 静态字段挪到了 `MaterialEditorUI.Session.SelectedMaterials`，写回接口也从 UI 搬到 `MaterialEditService`。0.2.5 起三套内部结构都能识别，同一份 DLL 可以通吃 3.5 / 3.7 / 5.0。
- **KKS 版（`KKS_MaterialEditor.dll` 3.7）**：程序集名和 KK 不同，选中材质在静态 `SelectedMaterials` 列表里，真正实现写回的是 `MEMaker` / `MEStudio`（BepInEx 插件，按进程加载），UI 实例从 BepInEx `Chainloader.PluginInfos` 取。DLL 不需要单独编一份，直接放进 KKS 的 `BepInEx/plugins/` 即可。
- **切到英文后按钮又被翻回中文**：如果装了 XUnity.AutoTranslator，它的 IMGUI 翻译会把 `Import` / `Refresh` / `Help` 等通用词按词表翻回中文。0.4.0 起界面文本统一加了 `U+180E` 忽略前缀，与 AutoTranslator 默认的 `IgnoreTextStartingWith=\u180e;` 配合；如果改过该配置，请保留这一项。

## 更新记录

- **v0.4.0**：界面重做为 Yuppi.Ui 风格深色圆角布局、浅蓝紫强调色；新增左上角「中 / EN」语言切换并本地化全部界面文本；屏蔽 XUnity.AutoTranslator 对插件界面文字的二次翻译；修正英文按钮宽度截断问题。

## 已知限制

- **json / txt 不带贴图**：只含参数，导入后目标材质仍用它自己的贴图；要整套复制请用「导出包（参数 + 贴图）」。
- **包里的贴图是 PNG 重采样**：原图不可读时会先 Blit 到 RenderTexture 再导出，颜色和透明通道按 PNG 存；Cubemap 和其它非 2D 贴图不导出。
- 参数列表来自 Material Editor 的 shader 面板定义（zipmod 的 `manifest.xml`）。**没有面板定义的自定义着色器导不出参数**。
- 导入尽量走 Material Editor 自己的写入接口（这样参数能随角色卡保存）；如果那个接口在当前版本不可用，会退化成直接改材质，**能立刻看到效果但不进角色卡数据**，需要再在面板里手动确认一次。
- 只处理数值参数（float / color / 贴图 UV），不处理渲染器开关、材质复制等其它 Material Editor 功能。

## 构建

```powershell
powershell -ExecutionPolicy Bypass -File tools/build.ps1 -Deploy
```

默认从 `E:\game\GDAkk\Koikatu` 取 `Koikatu_Data\Managed` 与 `BepInEx\core` 的引用，产物在 `dist/KK_MaterialPreset.dll`，
加 `-Deploy` 会备份并复制到 `BepInEx/plugins/`。
