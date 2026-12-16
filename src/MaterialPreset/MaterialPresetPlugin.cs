using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace KK_MaterialPreset
{
    /// <summary>
    /// 从 Material Editor 当前选中的材质导出 / 导入参数（json 或 txt，不含贴图本体），
    /// 文件写在游戏根目录 UserData/ 下，方便跨游戏、跨存档分享。
    /// 窗口样式和布局规范对齐 HotReload。
    /// </summary>
    [BepInPlugin(Guid, DisplayName, Version)]
    [BepInDependency(MaterialEditorGuid, BepInDependency.DependencyFlags.SoftDependency)]
    public class MaterialPresetPlugin : BaseUnityPlugin
    {
        public const string Guid = "com.dowond.kk.materialpreset";
        public const string DisplayName = "Material Preset";
        public const string Version = "0.4.0";
        public const string MaterialEditorGuid = "com.deathweasel.bepinex.materialeditor";

        const float WindowWidth = 460f;
        const float WindowHeight = 660f;
        const float TitleHeight = 28f;
        const float Pad = 10f;

        internal static MaterialPresetPlugin Instance;
        internal static ManualLogSource Log;

        static ConfigEntry<KeyboardShortcut> _hotkey;
        static ConfigEntry<string> _subFolder;
        static ConfigEntry<string> _language;

        bool _visible;
        bool _collapsed;
        bool _noteOpen;
        bool _helpOpen;
        bool _dragging;
        float _pendingHeight;
        float _cacheCleanAt;
        string _noteText = "";
        string _status = "";
        float _statusUntil;
        Vector2 _scroll;
        List<PresetFile> _files;
        Font _font;
        Harmony _harmony;

        Rect _rect = new Rect(60f, 40f, WindowWidth, WindowHeight);
        Rect _noteRect = new Rect(200f, 180f, 480f, 300f);
        Rect _helpRect = new Rect(160f, 80f, 460f, 620f);

        GUIStyle _windowStyle;
        GUIStyle _titleStyle;
        GUIStyle _boxStyle;
        GUIStyle _headerStyle;
        GUIStyle _rowStyle;
        GUIStyle _smallStyle;
        GUIStyle _buttonStyle;
        GUIStyle _groupTitleStyle;
        GUIStyle _labelStyle;
        GUIStyle _labelClipStyle;
        GUIStyle _hintStyle;
        GUIStyle _scrollStyle;
        GUIStyle _textAreaStyle;
        Texture2D _texWindow;
        Texture2D _texTitleBg;
        Texture2D _texBox;
        Texture2D _texHeader;
        Texture2D _texRow;
        Texture2D _texButton;
        Texture2D _texButtonHover;
        Texture2D _texButtonActive;
        Texture2D _texField;

        string Folder
        {
            get
            {
                string gameRoot = Path.GetDirectoryName(Application.dataPath);
                return Path.Combine(Path.Combine(gameRoot, "UserData"), _subFolder.Value);
            }
        }

        /// <summary>导入包时解压贴图的暂存目录。MaterialEditor 的贴图接口要到下一次 Update 才读文件，
        /// 所以这里不能导入完就删，留一段时间再清。</summary>
        string CacheFolder
        {
            get { return Path.Combine(Folder, ".cache"); }
        }

        void Awake()
        {
            Instance = this;
            Log = Logger;
            _hotkey = Config.Bind("界面", "打开窗口", new KeyboardShortcut(KeyCode.F9, KeyCode.LeftControl),
                "开关「材质参数预设」窗口");
            _subFolder = Config.Bind("导出", "UserData 子目录", "MaterialPreset",
                "导出文件放在 游戏根目录/UserData/<该目录>/ 下，留空则直接放 UserData");
            _language = Config.Bind("界面", "语言", "zh", "界面语言：zh / en；窗口左上角按钮也可以切换");
            L10n.Load(_language.Value);

            try
            {
                _harmony = new Harmony(Guid);
                _harmony.PatchAll();
            }
            catch (Exception e)
            {
                Log.LogError("Harmony 补丁失败（拖窗口会带动模型）: " + e);
            }

            MaterialEditorBridge.EnsureInit();
            // 上次没退干净留下的贴图暂存目录，启动时直接清掉
            ClearTextureCache(true);
            RefreshFiles();
            Log.LogInfo(DisplayName + " " + Version + " 已加载，导出目录: " + Folder);
        }

        void OnDestroy()
        {
            InputBlock.Clear();
            if (_harmony != null)
            {
                try { _harmony.UnpatchSelf(); }
                catch (Exception) { }
                _harmony = null;
            }
            DestroyTexture(ref _texWindow);
            DestroyTexture(ref _texTitleBg);
            DestroyTexture(ref _texBox);
            DestroyTexture(ref _texHeader);
            DestroyTexture(ref _texRow);
            DestroyTexture(ref _texButton);
            DestroyTexture(ref _texButtonHover);
            DestroyTexture(ref _texButtonActive);
            DestroyTexture(ref _texField);
        }

        static void DestroyTexture(ref Texture2D texture)
        {
            if (texture == null) return;
            UnityEngine.Object.Destroy(texture);
            texture = null;
        }

        void CloseWindow()
        {
            _visible = false;
            _collapsed = false;
            _noteOpen = false;
            _helpOpen = false;
            _dragging = false;
            InputBlock.Clear();
        }

        void Update()
        {
            if (_hotkey.Value.IsDown())
            {
                if (_visible) CloseWindow();
                else
                {
                    _visible = true;
                    RefreshFiles();
                }
            }

            if (Time.realtimeSinceStartup >= _cacheCleanAt)
            {
                _cacheCleanAt = Time.realtimeSinceStartup + 30f;
                ClearTextureCache(false);
            }

            InputBlock.Visible = _visible;
            InputBlock.Dragging = _visible && _dragging;
            InputBlock.Rects.Clear();
            if (_visible)
            {
                InputBlock.Rects.Add(_rect);
                if (_noteOpen) InputBlock.Rects.Add(_noteRect);
                if (_helpOpen) InputBlock.Rects.Add(_helpRect);
            }
        }

        void OnGUI()
        {
            if (!_visible)
            {
                InputBlock.Rects.Clear();
                return;
            }

            // Input.mousePosition 被冻结后，只能靠 IMGUI 事件里的真实鼠标位置判断鼠标什么时候离开窗口
            Event current = Event.current;
            if (current != null && current.type != EventType.Used)
                InputBlock.RawMouse = new Vector3(current.mousePosition.x, Screen.height - current.mousePosition.y, 0f);

            EnsureFont();
            EnsureStyle();

            Font previous = GUI.skin.font;
            if (_font != null) GUI.skin.font = _font;
            try
            {
                _rect = GUI.Window(0x4D505231, _rect, DrawMain, GUIContent.none, _windowStyle);
                // GUI.Window 的返回值会覆盖窗口函数里改的高度，折叠请求在这里补上
                if (_pendingHeight > 0f)
                {
                    _rect.height = _pendingHeight;
                    _pendingHeight = 0f;
                }
                if (_helpOpen)
                    _helpRect = GUI.Window(0x4D505233, _helpRect, DrawHelp, GUIContent.none, _windowStyle);
                if (_noteOpen)
                    _noteRect = GUI.Window(0x4D505232, _noteRect, DrawNote, GUIContent.none, _windowStyle);
            }
            finally
            {
                GUI.skin.font = previous;
            }
        }

        bool DrawFrame(ref Rect rect, string title, bool allowMinimize, float expandedHeight)
        {
            GUI.DrawTexture(new Rect(0f, 0f, rect.width, rect.height), _texWindow);

            Rect langRect = new Rect(5f, 5f, 30f, 18f);
            if (GUI.Button(langRect, L10n.ShortName, _smallStyle))
            {
                L10n.Next();
                _language.Value = L10n.Code;
            }

            Rect titleRect = new Rect(40f, 1f, rect.width - 100f, TitleHeight);
            GUI.Label(titleRect, L10n.T(title), _titleStyle);

            Rect minRect = new Rect(rect.width - 50f, 5f, 20f, 18f);
            Rect closeRect = new Rect(rect.width - 27f, 5f, 20f, 18f);
            if (allowMinimize && GUI.Button(minRect, _collapsed ? "+" : "-", _smallStyle))
            {
                _collapsed = !_collapsed;
                _pendingHeight = _collapsed ? TitleHeight + 2f : expandedHeight;
            }
            bool closed = GUI.Button(closeRect, "x", _smallStyle);

            Event e = Event.current;
            bool onControl = langRect.Contains(e.mousePosition) || closeRect.Contains(e.mousePosition) ||
                             (allowMinimize && minRect.Contains(e.mousePosition));
            if (e.type == EventType.MouseDown && titleRect.Contains(e.mousePosition) && !onControl) _dragging = true;
            else if (e.type == EventType.MouseUp) _dragging = false;

            GUI.DragWindow(titleRect);
            return closed;
        }

        void DrawMain(int id)
        {
            if (DrawFrame(ref _rect, "材质参数预设  -  Material Preset", true, WindowHeight))
            {
                CloseWindow();
                return;
            }
            if (_collapsed) return;

            Material material = MaterialEditorBridge.Ready ? MaterialEditorBridge.SelectedMaterial : null;
            string shaderName = "";
            int propCount = 0;
            int textureCount = 0;
            if (material != null)
            {
                shaderName = material.shader != null ? material.shader.name : L10n.T("<无着色器>");
                List<MaterialEditorBridge.PropInfo> props = MaterialEditorBridge.GetProperties(shaderName);
                propCount = props.Count;
                for (int i = 0; i < props.Count; i++)
                    if (props[i].Type == "Texture") textureCount++;
            }

            float bodyTop = TitleHeight + Pad;
            float bodyHeight = _rect.height - bodyTop - Pad - 16f;
            if (bodyHeight < 160f) bodyHeight = 160f;

            GUILayout.BeginArea(new Rect(Pad, bodyTop, _rect.width - Pad * 2f, bodyHeight));

            // ---------- 预设列表（占满上方剩余空间） ----------
            GUILayout.BeginVertical(_boxStyle, GUILayout.ExpandHeight(true));
            GUILayout.BeginHorizontal(_headerStyle);
            GUILayout.Label(string.Format(L10n.T("已 导 出 的 预 设  （{0}）"), _files == null ? 0 : _files.Count), _groupTitleStyle);
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);

            _scroll = GUILayout.BeginScrollView(_scroll, _scrollStyle);
            if (_files != null && _files.Count > 0)
            {
                for (int i = 0; i < _files.Count; i++)
                {
                    PresetFile file = _files[i];
                    GUILayout.BeginVertical(_rowStyle);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label((i + 1).ToString("00"), _hintStyle, GUILayout.Width(26f));
                    GUILayout.Label(Trim(file.Name, 40), _labelClipStyle, GUILayout.ExpandWidth(true));
                    if (GUILayout.Button(L10n.BtnImport, _buttonStyle, GUILayout.Width(58f), GUILayout.Height(22f))) ImportFile(file);
                    if (GUILayout.Button(L10n.BtnDelete, _buttonStyle, GUILayout.Width(36f), GUILayout.Height(22f))) DeleteFile(file);
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    GUILayout.Space(28f);
                    GUILayout.Label(string.IsNullOrEmpty(file.Note) ? L10n.T("（无备注）") : Trim(file.Note, 32),
                        _hintStyle, GUILayout.ExpandWidth(true));
                    GUILayout.EndHorizontal();
                    GUILayout.EndVertical();
                    GUILayout.Space(4f);
                }
            }
            else
            {
                GUILayout.Label(L10n.T("这里还没有预设文件。点下面的「导出…」生成一个。"), _labelStyle);
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // ---------- 当前材质 ----------
            GUILayout.BeginVertical(_boxStyle);
            GUILayout.BeginHorizontal(_headerStyle);
            GUILayout.Label(L10n.T("当 前 材 质"), _groupTitleStyle);
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
            if (!MaterialEditorBridge.Ready)
            {
                GUILayout.Label(L10n.T("Material Editor 不可用：") + MaterialEditorBridge.Error, _labelStyle);
            }
            else if (material == null)
            {
                GUILayout.Label(L10n.T("还没有选中材质：先在 Material Editor 面板里点开一个材质。"), _labelStyle);
            }
            else
            {
                GUILayout.Label(L10n.T("材质：") + material.name, _labelClipStyle);
                GUILayout.Label(L10n.T("着色器：") + shaderName, _labelClipStyle);
                GUILayout.Label(string.Format(L10n.T("可导出参数：{0} 项，贴图 {1} 张（导出包能连贴图一起打包）"), propCount, textureCount), _labelStyle);
            }
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            // ---------- 按钮 ----------
            GUILayout.BeginHorizontal();
            bool wasEnabled = GUI.enabled;
            GUI.enabled = material != null;
            if (GUILayout.Button(L10n.BtnExport, _buttonStyle, GUILayout.Height(26f), GUILayout.ExpandWidth(true)))
            {
                _noteText = "";
                _noteOpen = true;
                _noteRect = new Rect(Screen.width * 0.5f - 240f, Screen.height * 0.5f - 150f, 480f, 300f);
            }
            GUI.enabled = wasEnabled;
            if (GUILayout.Button(L10n.BtnRefresh, _buttonStyle, GUILayout.Height(26f), GUILayout.ExpandWidth(true))) RefreshFiles();
            if (GUILayout.Button(L10n.BtnOpenFolder, _buttonStyle, GUILayout.Height(26f), GUILayout.ExpandWidth(true))) OpenFolder();
            if (GUILayout.Button(L10n.BtnHelp, _buttonStyle, GUILayout.Height(26f), GUILayout.ExpandWidth(true)))
            {
                _helpOpen = !_helpOpen;
                _helpRect = new Rect(Screen.width * 0.5f - 230f, Screen.height * 0.5f - 310f, 460f, 620f);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            // ---------- 目录 / 状态 ----------
            GUILayout.Label(L10n.T("目录：") + Folder, _hintStyle);

            string statusLine = Time.realtimeSinceStartup < _statusUntil && !string.IsNullOrEmpty(_status) ? _status : " ";
            GUILayout.Label(statusLine, _hintStyle);

            GUILayout.EndArea();
        }

        void DrawHelp(int id)
        {
            if (DrawFrame(ref _helpRect, "用法说明", false, _helpRect.height))
            {
                _helpOpen = false;
                return;
            }

            GUILayout.BeginArea(new Rect(Pad, TitleHeight + Pad, _helpRect.width - Pad * 2f, _helpRect.height - TitleHeight - Pad * 2f - 16f));

            GUILayout.BeginVertical(_boxStyle);
            GUILayout.BeginHorizontal(_headerStyle);
            GUILayout.Label(L10n.T("导 出"), _groupTitleStyle);
            GUILayout.EndHorizontal();
            GUILayout.Label(L10n.T("1. 在 Material Editor 面板里点开要分享的材质"), _labelStyle);
            GUILayout.Label(L10n.T("2. 点「导出…」，在弹出的窗口里写备注（可以不写）"), _labelStyle);
            GUILayout.Label(L10n.T("3. 想连贴图一起给：选「导出包（参数 + 贴图）」"), _labelStyle);
            GUILayout.Label(L10n.T("   只要参数：选「导出 JSON」或「导出 TXT」"), _labelStyle);
            GUILayout.Label(L10n.T("4. 文件写到 UserData/MaterialPreset/"), _labelStyle);
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            GUILayout.BeginVertical(_boxStyle);
            GUILayout.BeginHorizontal(_headerStyle);
            GUILayout.Label(L10n.T("导 入"), _groupTitleStyle);
            GUILayout.EndHorizontal();
            GUILayout.Label(L10n.T("1. 把对方给的文件放进自己的 UserData/MaterialPreset/"), _labelStyle);
            GUILayout.Label(L10n.T("2. 回到本窗口点「刷新列表」"), _labelStyle);
            GUILayout.Label(L10n.T("3. 在 Material Editor 里选中目标材质"), _labelStyle);
            GUILayout.Label(L10n.T("4. 在列表里点对应的「导入」"), _labelStyle);
            GUILayout.Label(L10n.T("   zip 包会连贴图一起写回，不需要对方另发图"), _labelStyle);
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            GUILayout.BeginVertical(_boxStyle);
            GUILayout.BeginHorizontal(_headerStyle);
            GUILayout.Label(L10n.T("注 意"), _groupTitleStyle);
            GUILayout.EndHorizontal();
            GUILayout.Label(L10n.T("· json / txt 只带数值参数和 UV，贴图要靠对方自己的 zipmod"), _labelStyle);
            GUILayout.Label(L10n.T("· 「导出包」会把贴图一起打包成 zip，对方导入就能整套复制"), _labelStyle);
            GUILayout.Label(L10n.T("· 着色器不同时，会先自动切换着色器再写参数"), _labelStyle);
            GUILayout.Label(L10n.T("· 没有 Material Editor 面板定义的着色器导不出参数"), _labelStyle);
            GUILayout.Label(L10n.T("· 只能拖标题栏；鼠标压在窗口上时不会带动下面的模型 / 视角"), _labelStyle);
            GUILayout.Label(L10n.T("· 右上角「-」收起、「x」关闭，Ctrl + F9 开关窗口"), _labelStyle);
            GUILayout.EndVertical();

            GUILayout.FlexibleSpace();

            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(L10n.T("知道了"), _buttonStyle, GUILayout.Width(120f), GUILayout.Height(28f))) _helpOpen = false;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.EndArea();
        }

        void DrawNote(int id)
        {
            if (DrawFrame(ref _noteRect, "导出预设（备注可留空）", false, _noteRect.height))
            {
                _noteOpen = false;
                return;
            }

            GUILayout.BeginArea(new Rect(Pad, TitleHeight + Pad, _noteRect.width - Pad * 2f, _noteRect.height - TitleHeight - Pad * 2f - 16f));

            GUILayout.BeginVertical(_boxStyle);
            GUILayout.BeginHorizontal(_headerStyle);
            GUILayout.Label(L10n.T("备 注"), _groupTitleStyle);
            GUILayout.EndHorizontal();
            GUILayout.Label(L10n.T("会写进文件，方便对方认出这是什么参数。可以留空。"), _labelStyle);
            _noteText = GUILayout.TextArea(_noteText ?? "", _textAreaStyle, GUILayout.Height(76f));
            GUILayout.EndVertical();

            GUILayout.FlexibleSpace();

            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(L10n.T("导出包（参数 + 贴图）"), _buttonStyle, GUILayout.Width(210f), GUILayout.Height(28f))) ExportPackage();
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);

            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(L10n.T("导出 JSON"), _buttonStyle, GUILayout.Width(110f), GUILayout.Height(28f))) Export("json");
            if (GUILayout.Button(L10n.T("导出 TXT"), _buttonStyle, GUILayout.Width(110f), GUILayout.Height(28f))) Export("txt");
            if (GUILayout.Button(L10n.T("取消"), _buttonStyle, GUILayout.Width(80f), GUILayout.Height(28f))) _noteOpen = false;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.EndArea();
        }

        void Export(string extension)
        {
            Material material = MaterialEditorBridge.SelectedMaterial;
            if (material == null)
            {
                SetStatus("没有选中的材质");
                _noteOpen = false;
                return;
            }

            try
            {
                PresetData preset = PresetIO.Capture(material);
                preset.Note = (_noteText ?? "").Trim();
                if (preset.Count == 0)
                {
                    SetStatus("这个材质没有可导出的数值参数");
                    _noteOpen = false;
                    return;
                }

                string folder = Folder;
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, PresetIO.BuildFileName(preset, extension));
                if (extension == "json") PresetIO.WriteJson(preset, path);
                else PresetIO.WriteTxt(preset, path);

                SetStatus(string.Format(L10n.T("已导出 {0}（{1} 项参数）"), Path.GetFileName(path), preset.Count));
                _noteOpen = false;
                RefreshFiles();
                Log.LogInfo("export -> " + path);
            }
            catch (Exception e)
            {
                SetStatus(string.Format(L10n.T("导出失败：{0}"), e.Message));
                Log.LogError(e);
            }
        }

        /// <summary>参数 + 贴图一起打包成 zip，对方导入后整套效果都能复制过去</summary>
        void ExportPackage()
        {
            Material material = MaterialEditorBridge.SelectedMaterial;
            if (material == null)
            {
                SetStatus("没有选中的材质");
                _noteOpen = false;
                return;
            }

            try
            {
                PresetData preset = PresetIO.Capture(material);
                preset.Note = (_noteText ?? "").Trim();

                Dictionary<string, byte[]> textures = new Dictionary<string, byte[]>();
                int textureCount = PresetIO.CaptureTextures(material, preset, textures);

                if (preset.Count == 0 && textureCount == 0)
                {
                    SetStatus("这个材质没有可导出的参数或贴图");
                    _noteOpen = false;
                    return;
                }

                Dictionary<string, byte[]> entries = new Dictionary<string, byte[]>();
                entries["preset.json"] = Encoding.UTF8.GetBytes(PresetIO.BuildJson(preset));
                entries["readme.txt"] = Encoding.UTF8.GetBytes(
                    "材质参数预设包\r\n" +
                    "shader: " + preset.ShaderName + "\r\n" +
                    "material: " + preset.MaterialName + "\r\n" +
                    "note: " + preset.Note + "\r\n" +
                    "\r\npreset.json 是参数，textures/ 里是贴图。\r\n" +
                    "导入方法：把包放进 UserData/MaterialPreset/，在 Material Editor 里选中目标材质，点本插件的「导入」。\r\n");
                foreach (KeyValuePair<string, byte[]> kv in textures) entries[kv.Key] = kv.Value;

                string folder = Folder;
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, PresetIO.BuildPackageName(preset));
                ZipStore.Write(path, entries);

                SetStatus(string.Format(L10n.T("已导出 {0}（{1} 项参数 + {2} 张贴图）"), Path.GetFileName(path), preset.Count, textureCount));
                _noteOpen = false;
                RefreshFiles();
                Log.LogInfo("export package -> " + path);
            }
            catch (Exception e)
            {
                SetStatus(string.Format(L10n.T("导出失败：{0}"), e.Message));
                Log.LogError(e);
            }
        }

        void ImportFile(PresetFile file)
        {
            if (string.Equals(Path.GetExtension(file.Path), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                ImportPackage(file);
                return;
            }

            Material material = MaterialEditorBridge.SelectedMaterial;
            if (material == null)
            {
                SetStatus("先在 Material Editor 里选中要导入的材质");
                return;
            }

            try
            {
                PresetData preset = PresetIO.Read(file.Path);
                string message;
                int applied = PresetIO.Apply(preset, material, out message);
                SetStatus(string.Format(L10n.T("已导入 {0}：{1} 项参数"), file.Name, applied) +
                          (string.IsNullOrEmpty(message) ? "" : string.Format(L10n.T("（{0}）"), message)));
                Log.LogInfo("import -> " + file.Path + " (" + applied + " props)");
            }
            catch (Exception e)
            {
                SetStatus(string.Format(L10n.T("导入失败：{0}"), e.Message));
                Log.LogError(e);
            }
        }

        /// <summary>导入 zip 包：先套参数，再把贴图写进材质（尽量走 Material Editor，能随角色卡保存）</summary>
        void ImportPackage(PresetFile file)
        {
            Material material = MaterialEditorBridge.SelectedMaterial;
            if (material == null)
            {
                SetStatus("先在 Material Editor 里选中要导入的材质");
                return;
            }

            string tempDir = null;
            try
            {
                Dictionary<string, byte[]> entries = ZipStore.ReadAll(file.Path);
                byte[] jsonData;
                if (!entries.TryGetValue("preset.json", out jsonData) || jsonData == null)
                {
                    SetStatus("包里没有 preset.json");
                    return;
                }

                PresetData preset = PresetIO.ParseJson(Encoding.UTF8.GetString(jsonData));
                string message;
                int applied = PresetIO.Apply(preset, material, out message);

                int textures = 0;
                if (preset.TextureFiles.Count > 0)
                {
                    // 不能放系统临时目录再立刻删：MaterialEditor 的贴图接口是下一帧才读文件的
                    tempDir = Path.Combine(CacheFolder, System.Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(tempDir);

                    foreach (KeyValuePair<string, string> kv in preset.TextureFiles)
                    {
                        byte[] data;
                        if (!entries.TryGetValue(kv.Value, out data) || data == null)
                        {
                            Log.LogWarning("包内缺少贴图 " + kv.Value);
                            continue;
                        }

                        string path = Path.Combine(tempDir, Path.GetFileName(kv.Value));
                        File.WriteAllBytes(path, data);

                        // Material Editor 的贴图接口是异步的（要等 Update 才真正设置），
                        // 找不到目标材质时还会静默失败，所以不管它报不报成功都再直接写一次，
                        // 保证画面立刻恢复；面板接口成功的那次负责把贴图记进角色卡数据
                        bool panelOk = MaterialEditorBridge.ApplyTexture(material, kv.Key, path);
                        bool directOk = ApplyTextureDirect(material, kv.Key, data);
                        Log.LogInfo("import texture " + kv.Key + " (" + kv.Value + ") panel=" + panelOk + " direct=" + directOk);

                        if (panelOk || directOk) textures++;
                        else Log.LogWarning("贴图写回失败: " + kv.Key);
                    }
                }

                SetStatus(string.Format(L10n.T("已导入 {0}：{1} 项参数"), file.Name, applied) +
                          (textures > 0 ? string.Format(L10n.T(" + {0} 张贴图"), textures) : "") +
                          (string.IsNullOrEmpty(message) ? "" : string.Format(L10n.T("（{0}）"), message)));
                Log.LogInfo("import package -> " + file.Path + " (" + applied + " props, " + textures + " textures)");
            }
            catch (Exception e)
            {
                SetStatus(string.Format(L10n.T("导入失败：{0}"), e.Message));
                Log.LogError(e);
            }
            // 解压目录不在这里删：MaterialEditor 的贴图接口要等下一次 Update 才读文件，
            // 由 ClearTextureCache 定时清理（超过 30 分钟没动过的目录）
        }

        /// <summary>
        /// 清贴图暂存目录：force = 启动时把上次残留的全删；
        /// 否则只删放了一分钟以上的（MaterialEditor 的贴图接口下一帧就读完文件了）
        /// </summary>
        void ClearTextureCache(bool force)
        {
            try
            {
                if (!Directory.Exists(CacheFolder)) return;

                string[] dirs = Directory.GetDirectories(CacheFolder);
                DateTime now = DateTime.Now;
                for (int i = 0; i < dirs.Length; i++)
                {
                    try
                    {
                        DirectoryInfo info = new DirectoryInfo(dirs[i]);
                        if (force || (now - info.LastWriteTime).TotalMinutes > 1)
                            Directory.Delete(dirs[i], true);
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
        }

        /// <summary>拿不到 Material Editor 写回接口时，直接把贴图塞进材质（立刻可见，但不进角色卡数据）</summary>
        static bool ApplyTextureDirect(Material material, string propName, byte[] png)
        {
            string actual = MaterialEditorBridge.ResolveName(material, propName);
            if (actual == null) return false;

            Texture2D texture = TexturePacker.Decode(png, propName);
            if (texture == null) return false;

            material.SetTexture(actual, texture);
            return true;
        }

        void DeleteFile(PresetFile file)
        {
            try
            {
                File.Delete(file.Path);
                SetStatus(string.Format(L10n.T("已删除 {0}"), file.Name));
                RefreshFiles();
            }
            catch (Exception e)
            {
                SetStatus(string.Format(L10n.T("删除失败：{0}"), e.Message));
            }
        }

        void RefreshFiles()
        {
            try { _files = PresetIO.List(Folder); }
            catch (Exception e)
            {
                _files = new List<PresetFile>();
                Log.LogWarning("列出预设失败: " + e.Message);
            }
        }

        void OpenFolder()
        {
            string folder = Folder;
            try { Directory.CreateDirectory(folder); }
            catch (Exception) { }

            // Mono 里 explorer.exe + 引号参数经常被二次转义，先让 shell 直接打开目录
            try
            {
                Process.Start(folder);
                Log.LogInfo("open folder -> " + folder);
                return;
            }
            catch (Exception e)
            {
                Log.LogWarning("Process.Start(folder) 失败: " + e.Message);
            }

            try
            {
                ProcessStartInfo info = new ProcessStartInfo("explorer.exe");
                info.Arguments = "\"" + folder + "\"";
                info.UseShellExecute = true;
                Process.Start(info);
                Log.LogInfo("open folder (explorer) -> " + folder);
            }
            catch (Exception e)
            {
                SetStatus(string.Format(L10n.T("打开文件夹失败：{0}（路径：{1}）"), e.Message, folder));
                Log.LogError(e);
            }
        }

        void SetStatus(string message)
        {
            message = L10n.T(message);
            _status = message;
            _statusUntil = Time.realtimeSinceStartup + 5f;
            Log.LogInfo(message);
        }

        void EnsureFont()
        {
            if (_font != null) return;
            try
            {
                _font = Font.CreateDynamicFontFromOSFont(
                    new string[] { "Microsoft YaHei", "Microsoft YaHei UI", "SimHei", "Arial Unicode MS" }, 13);
            }
            catch (Exception) { _font = null; }
        }

        void EnsureStyle()
        {
            if (_windowStyle != null) return;

            // 配色取自 Yuppi.Ui：深色面板 + 更浅的蓝紫强调色
            Color line = new Color(0.23f, 0.24f, 0.27f, 1f);
            Color accent = new Color(0.73f, 0.78f, 1f, 1f);
            Color text = new Color(0.89f, 0.89f, 0.91f, 1f);
            Color muted = new Color(0.55f, 0.57f, 0.60f, 1f);

            _texWindow = MakeRoundTexture(22, 10, new Color(0.08f, 0.08f, 0.08f, 1f), line);
            _texBox = MakeRoundTexture(18, 8, new Color(0.13f, 0.13f, 0.15f, 1f), line);
            _texHeader = MakeHeaderTexture(new Color(0.17f, 0.18f, 0.20f, 1f), accent, line);
            _texRow = MakeRoundTexture(14, 6, new Color(0.16f, 0.16f, 0.18f, 1f), new Color(0.27f, 0.28f, 0.31f, 1f));
            _texButton = MakeRoundTexture(14, 6, new Color(0.17f, 0.18f, 0.20f, 1f), line);
            _texButtonHover = MakeRoundTexture(14, 6, new Color(0.26f, 0.30f, 0.46f, 1f), accent);
            _texButtonActive = MakeRoundTexture(14, 6, accent, accent);
            _texField = MakeRoundTexture(14, 6, new Color(0.07f, 0.07f, 0.08f, 1f), line);
            _texTitleBg = MakeRoundTexture(14, 6, new Color(0.17f, 0.18f, 0.20f, 1f), line);

            _windowStyle = new GUIStyle(GUI.skin.box);
            _windowStyle.normal.background = _texWindow;
            _windowStyle.border = new RectOffset(10, 10, 10, 10);
            _windowStyle.padding = new RectOffset(0, 0, 0, 0);
            _windowStyle.margin = new RectOffset(0, 0, 0, 0);

            _titleStyle = new GUIStyle(GUI.skin.label);
            _titleStyle.normal.background = _texTitleBg;
            _titleStyle.normal.textColor = text;
            _titleStyle.alignment = TextAnchor.MiddleCenter;
            _titleStyle.fontStyle = FontStyle.Bold;
            _titleStyle.fontSize = 12;
            _titleStyle.border = new RectOffset(6, 6, 6, 6);
            _titleStyle.padding = new RectOffset(4, 4, 0, 0);
            _titleStyle.clipping = TextClipping.Clip;

            _boxStyle = new GUIStyle(GUI.skin.box);
            _boxStyle.normal.background = _texBox;
            _boxStyle.border = new RectOffset(8, 8, 8, 8);
            _boxStyle.padding = new RectOffset(8, 8, 8, 8);
            _boxStyle.margin = new RectOffset(0, 0, 0, 0);

            _headerStyle = new GUIStyle(GUI.skin.box);
            _headerStyle.normal.background = _texHeader;
            _headerStyle.border = new RectOffset(3, 1, 1, 1);
            _headerStyle.padding = new RectOffset(8, 4, 3, 3);
            _headerStyle.margin = new RectOffset(0, 0, 0, 0);

            _rowStyle = new GUIStyle(GUI.skin.box);
            _rowStyle.normal.background = _texRow;
            _rowStyle.border = new RectOffset(6, 6, 6, 6);
            _rowStyle.padding = new RectOffset(6, 6, 5, 5);
            _rowStyle.margin = new RectOffset(0, 0, 0, 0);

            _groupTitleStyle = new GUIStyle(GUI.skin.label);
            _groupTitleStyle.normal.textColor = text;
            _groupTitleStyle.alignment = TextAnchor.MiddleLeft;
            _groupTitleStyle.fontStyle = FontStyle.Bold;
            _groupTitleStyle.fontSize = 12;
            _groupTitleStyle.clipping = TextClipping.Clip;

            _labelStyle = new GUIStyle(GUI.skin.label);
            _labelStyle.normal.textColor = text;
            _labelStyle.fontSize = 12;
            _labelStyle.wordWrap = true;
            _labelStyle.padding = new RectOffset(2, 2, 1, 1);

            _labelClipStyle = new GUIStyle(_labelStyle);
            _labelClipStyle.wordWrap = false;
            _labelClipStyle.clipping = TextClipping.Clip;
            _labelClipStyle.alignment = TextAnchor.MiddleLeft;

            _hintStyle = new GUIStyle(GUI.skin.label);
            _hintStyle.normal.textColor = muted;
            _hintStyle.fontSize = 11;
            _hintStyle.alignment = TextAnchor.MiddleLeft;
            _hintStyle.clipping = TextClipping.Clip;
            _hintStyle.wordWrap = false;

            _buttonStyle = new GUIStyle(GUI.skin.button);
            _buttonStyle.normal.background = _texButton;
            _buttonStyle.hover.background = _texButtonHover;
            _buttonStyle.active.background = _texButtonActive;
            _buttonStyle.normal.textColor = text;
            _buttonStyle.hover.textColor = Color.white;
            _buttonStyle.active.textColor = new Color(0.10f, 0.12f, 0.20f, 1f);
            _buttonStyle.alignment = TextAnchor.MiddleCenter;
            _buttonStyle.fontSize = 12;
            _buttonStyle.border = new RectOffset(6, 6, 6, 6);
            _buttonStyle.padding = new RectOffset(6, 6, 3, 3);

            _smallStyle = new GUIStyle(_buttonStyle);
            _smallStyle.fontSize = 11;
            _smallStyle.padding = new RectOffset(0, 0, 0, 0);
            _smallStyle.margin = new RectOffset(0, 0, 0, 0);

            // 列表区不画默认的黑色半透明底，直接嵌在面板里
            _scrollStyle = new GUIStyle(GUI.skin.scrollView);
            _scrollStyle.normal.background = null;
            _scrollStyle.hover.background = null;
            _scrollStyle.active.background = null;
            _scrollStyle.focused.background = null;
            _scrollStyle.border = new RectOffset(0, 0, 0, 0);
            _scrollStyle.padding = new RectOffset(0, 0, 0, 0);

            _textAreaStyle = new GUIStyle(GUI.skin.textArea);
            _textAreaStyle.normal.background = _texField;
            _textAreaStyle.focused.background = _texField;
            _textAreaStyle.normal.textColor = text;
            _textAreaStyle.focused.textColor = Color.white;
            _textAreaStyle.padding = new RectOffset(6, 6, 4, 4);
            _textAreaStyle.border = new RectOffset(6, 6, 6, 6);
            _textAreaStyle.fontSize = 12;
            _textAreaStyle.wordWrap = true;

            if (_font != null)
            {
                _titleStyle.font = _font;
                _groupTitleStyle.font = _font;
                _labelStyle.font = _font;
                _labelClipStyle.font = _font;
                _hintStyle.font = _font;
                _buttonStyle.font = _font;
                _smallStyle.font = _font;
                _textAreaStyle.font = _font;
            }
        }

        /// <summary>按字符数截断（超出部分用 … 收尾），文件名列固定宽度，必须自己截，否则会把右边按钮挤出去</summary>
        static string Trim(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = text.Replace('\n', ' ').Replace('\r', ' ');
            return text.Length <= max ? text : text.Substring(0, max) + "…";
        }

        static Texture2D MakeRoundTexture(int size, int radius, Color fill, Color border)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.hideFlags = HideFlags.HideAndDontSave;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(radius - x, x - (size - 1 - radius), 0f);
                    float dy = Mathf.Max(radius - y, y - (size - 1 - radius), 0f);
                    bool inside = dx * dx + dy * dy <= radius * radius;
                    bool edge = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                    texture.SetPixel(x, y, inside ? (edge ? border : fill) : Color.clear);
                }
            }
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.Apply();
            return texture;
        }

        static Texture2D MakeHeaderTexture(Color fill, Color accent, Color border)
        {
            Texture2D texture = new Texture2D(6, 6, TextureFormat.RGBA32, false);
            texture.hideFlags = HideFlags.HideAndDontSave;
            for (int y = 0; y < 6; y++)
            {
                for (int x = 0; x < 6; x++)
                {
                    Color c = x < 3 ? accent : ((x == 5 || y == 0 || y == 5) ? border : fill);
                    texture.SetPixel(x, y, c);
                }
            }
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.Apply();
            return texture;
        }


    }
}
