using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace KK_MaterialPreset
{
    /// <summary>
    /// 通过反射对接 Material Editor 的 API，避免编译期依赖它的具体版本和程序集名
    /// （KK 是 KK_MaterialEditor.dll，KKS 是 KKS_MaterialEditor.dll）。
    /// 需要的东西：
    ///   MaterialEditorUI.SelectedMaterial / SelectedMaterials / Session.SelectedMaterials  (面板当前选中的材质)
    ///   MaterialEditorUI.CurrentData / CurrentGameObject                                   (材质所属的数据对象)
    ///   MaterialEditService.SetMaterial*Property / MaterialEditorUI.SetMaterial*Property
    ///                                                                                      (写回面板数据，能随角色卡保存)
    ///   MaterialEditorPluginBase.XMLShaderProperties                                        (shader 属性名与类型)
    ///
    /// 3.5.x：SelectedMaterial 是静态单值字段，写回方法是 UI 上的实例方法。
    /// 3.7.x（KKS）：SelectedMaterials 是静态列表，写回方法在 MEMaker / MEStudio 里实现，
    ///        CurrentData / CurrentGameObject 仍是 UI 实例字段，UI 实例从场景里找。
    /// 5.0.x：选中材质和当前目标都搬到静态字段 Session（MaterialEditorSessionState），
    ///        写回方法搬到 MaterialEditService，实例从静态字段 MaterialEditorUI.ActiveUi 取。
    /// </summary>
    internal static class MaterialEditorBridge
    {
        const string UiTypeName = "MaterialEditorAPI.MaterialEditorUI";
        const string PluginBaseTypeName = "MaterialEditorAPI.MaterialEditorPluginBase";
        const BindingFlags Stat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags AnyMember = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static bool _ok;
        static float _retryAt;
        static string _error = "正在查找 Material Editor…";

        static Type _uiType;

        // 选中材质（3.5 单值 / 3.7 静态列表）
        static FieldInfo _fiSelectedMaterial;
        static FieldInfo _fiSelectedMaterials;
        // 5.0：UI 实例与会话状态
        static FieldInfo _fiActiveUi;
        static FieldInfo _fiSession;
        static FieldInfo _fiSessionSelectedMaterials;
        static FieldInfo _fiSessionCurrentData;
        static FieldInfo _fiSessionCurrentGameObject;
        // 3.5 / 3.7：当前目标（UI 实例字段）
        static FieldInfo _fiCurrentData;
        static FieldInfo _fiCurrentGameObject;

        // 5.0 的写回入口
        static PropertyInfo _piEditService;

        static FieldInfo _fiXmlShaderProperties;
        static FieldInfo _fiLoadedShaders;
        static MethodInfo _miSetFloat;
        static MethodInfo _miSetColor;
        static MethodInfo _miSetTexture;
        static MethodInfo _miSetTextureScale;
        static MethodInfo _miSetTextureOffset;
        static MethodInfo _miSetShader;

        // 3.5 / 3.7：UI 是 abstract 基类，实例要从场景里的具体实现（MEMaker / MEStudio）拿
        static Type[] _uiImplTypes;
        static object _uiInstanceCache;
        static float _uiRetryAt;
        static MethodInfo _miFindObjectOfType;
        static Type _chainloaderType;

        public static bool Ready { get { EnsureInit(); return _ok; } }
        public static string Error { get { EnsureInit(); return _error; } }

        public static Material SelectedMaterial
        {
            get
            {
                EnsureInit();
                if (!_ok) return null;
                try
                {
                    // 3.5
                    if (_fiSelectedMaterial != null)
                        return _fiSelectedMaterial.GetValue(null) as Material;

                    // 3.7
                    if (_fiSelectedMaterials != null)
                        return LastMaterial(_fiSelectedMaterials.GetValue(null) as IList);

                    // 5.0
                    object session = SessionInstance();
                    if (session != null && _fiSessionSelectedMaterials != null)
                        return LastMaterial(_fiSessionSelectedMaterials.GetValue(session) as IList);
                }
                catch (Exception) { }
                return null;
            }
        }

        static Material LastMaterial(IList selected)
        {
            if (selected == null) return null;
            // 多选时取最后选中的那个（面板同一时间只展开一个材质）
            for (int i = selected.Count - 1; i >= 0; i--)
            {
                Material material = selected[i] as Material;
                if (material != null) return material;
            }
            return null;
        }

        public static object CurrentData
        {
            get
            {
                EnsureInit();
                if (!_ok) return null;
                return ReadTarget(_fiSessionCurrentData, _fiCurrentData);
            }
        }

        public static GameObject CurrentGameObject
        {
            get
            {
                EnsureInit();
                if (!_ok) return null;
                return ReadTarget(_fiSessionCurrentGameObject, _fiCurrentGameObject) as GameObject;
            }
        }

        static object SessionInstance()
        {
            if (_fiSession == null) return null;
            try { return _fiSession.GetValue(null); }
            catch (Exception) { return null; }
        }

        /// <summary>5.0 是静态字段 ActiveUi；3.5 / 3.7 是场景里的 MEMaker / MEStudio</summary>
        static object UiInstance()
        {
            if (_fiActiveUi != null)
            {
                try
                {
                    object active = _fiActiveUi.GetValue(null);
                    if (active != null) return active;
                }
                catch (Exception) { }
                return null;
            }

            UnityEngine.Object cached = _uiInstanceCache as UnityEngine.Object;
            if (cached != null) return cached;
            _uiInstanceCache = null;

            float now = Time.realtimeSinceStartup;
            if (now < _uiRetryAt) return null;
            _uiRetryAt = now + 1f;
            return _uiInstanceCache = FindUiInstance();
        }

        static object FindUiInstance()
        {
            if (_uiType == null) return null;

            object instance = FindUiInstanceInChainloader();
            if (instance != null) return instance;
            return FindUiInstanceInScene();
        }

        /// <summary>3.5 / 3.7 的 MEMaker / MEStudio 本身就是 BepInEx 插件（按进程加载），从 Chainloader 拿最稳</summary>
        static object FindUiInstanceInChainloader()
        {
            if (_chainloaderType == null)
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    if (assemblies[i].GetName().Name != "BepInEx") continue;
                    _chainloaderType = assemblies[i].GetType("BepInEx.Bootstrap.Chainloader", false);
                    if (_chainloaderType != null) break;
                }
                if (_chainloaderType == null) return null;
            }

            PropertyInfo piInfos = _chainloaderType.GetProperty("PluginInfos", Stat);
            if (piInfos == null) return null;

            IDictionary infos;
            try { infos = piInfos.GetValue(null, null) as IDictionary; }
            catch (Exception) { return null; }
            if (infos == null) return null;

            foreach (DictionaryEntry entry in infos)
            {
                object info = entry.Value;
                if (info == null) continue;
                try
                {
                    PropertyInfo piInstance = info.GetType().GetProperty("Instance", AnyMember);
                    if (piInstance == null) continue;
                    UnityEngine.Object instance = piInstance.GetValue(info, null) as UnityEngine.Object;
                    if (instance == null) continue;
                    if (_uiType.IsAssignableFrom(instance.GetType())) return instance;
                }
                catch (Exception) { }
            }
            return null;
        }

        static object FindUiInstanceInScene()
        {
            if (_miFindObjectOfType == null)
                _miFindObjectOfType = typeof(UnityEngine.Object).GetMethod("FindObjectOfType", new Type[] { typeof(Type) });
            if (_miFindObjectOfType == null) return null;

            if (_uiImplTypes == null)
            {
                List<Type> impls = new List<Type>();
                Type[] all = GetTypesSafe(_uiType.Assembly);
                for (int i = 0; i < all.Length; i++)
                {
                    Type t = all[i];
                    if (t == null || t.IsAbstract) continue;
                    if (_uiType.IsAssignableFrom(t)) impls.Add(t);
                }
                _uiImplTypes = impls.ToArray();
            }

            for (int i = 0; i < _uiImplTypes.Length; i++)
            {
                try
                {
                    object instance = _miFindObjectOfType.Invoke(null, new object[] { _uiImplTypes[i] });
                    if (instance != null) return instance;
                }
                catch (Exception) { }
            }
            return null;
        }

        static Type[] GetTypesSafe(Assembly asm)
        {
            try { return asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { return e.Types; }
            catch (Exception) { return new Type[0]; }
        }

        /// <summary>5.0 的写回服务；UI 没打开或没有该属性时返回 null</summary>
        static object EditService()
        {
            object ui = UiInstance();
            if (ui == null || _piEditService == null) return null;
            try { return _piEditService.GetValue(ui, null); }
            catch (Exception) { return null; }
        }

        /// <summary>5.0 读 Session，3.5 / 3.7 读 UI 上的实例字段</summary>
        static object ReadTarget(FieldInfo sessionField, FieldInfo uiField)
        {
            try
            {
                object session = SessionInstance();
                if (sessionField != null && session != null) return sessionField.GetValue(session);

                if (uiField != null)
                {
                    if (uiField.IsStatic) return uiField.GetValue(null);
                    object ui = UiInstance();
                    if (ui != null) return uiField.GetValue(ui);
                }
            }
            catch (Exception) { }
            return null;
        }

        public static void EnsureInit()
        {
            if (_ok) return;
            float now = Time.realtimeSinceStartup;
            if (now < _retryAt) return;
            _retryAt = now + 2f;
            try { Init(); }
            catch (Exception e) { _error = "读取 Material Editor 失败: " + e.Message; }
        }

        static void Init()
        {
            // 程序集名不固定：KK 是 KK_MaterialEditor，KKS 是 KKS_MaterialEditor，直接按类型找
            Assembly asm = null;
            Type uiType = null;
            Type pluginBaseType = null;
            Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < all.Length; i++)
            {
                Type t = all[i].GetType(UiTypeName, false);
                if (t == null) continue;
                Type p = all[i].GetType(PluginBaseTypeName, false);
                if (p == null) continue;
                asm = all[i];
                uiType = t;
                pluginBaseType = p;
                break;
            }
            if (asm == null)
            {
                _error = "未找到 Material Editor（KK_MaterialEditor.dll / KKS_MaterialEditor.dll）";
                return;
            }

            if (uiType != _uiType) { _uiImplTypes = null; _uiInstanceCache = null; }
            _uiType = uiType;

            _fiSelectedMaterial = _uiType.GetField("SelectedMaterial", AnyMember);
            _fiSelectedMaterials = _uiType.GetField("SelectedMaterials", AnyMember);
            _fiActiveUi = _uiType.GetField("ActiveUi", Stat);
            _fiSession = _uiType.GetField("Session", Stat);
            if (_fiSession != null)
            {
                Type sessionType = _fiSession.FieldType;
                _fiSessionSelectedMaterials = sessionType.GetField("SelectedMaterials", AnyMember);
                _fiSessionCurrentData = sessionType.GetField("CurrentData", AnyMember);
                _fiSessionCurrentGameObject = sessionType.GetField("CurrentGameObject", AnyMember);
            }
            _fiCurrentData = _uiType.GetField("CurrentData", AnyMember);
            _fiCurrentGameObject = _uiType.GetField("CurrentGameObject", AnyMember);

            _piEditService = _uiType.GetProperty("EditService", AnyMember);

            _fiXmlShaderProperties = pluginBaseType.GetField("XMLShaderProperties", Stat);
            _fiLoadedShaders = pluginBaseType.GetField("LoadedShaders", Stat);

            // 5.0 写回在 MaterialEditService 上，3.5 / 3.7 在 UI（abstract，由 MEMaker / MEStudio 实现）
            Type writeType = _piEditService != null ? _piEditService.PropertyType : _uiType;
            _miSetFloat = FindMethod(writeType, "SetMaterialFloatProperty",
                typeof(object), typeof(Material), typeof(string), typeof(float), typeof(GameObject));
            _miSetColor = FindMethod(writeType, "SetMaterialColorProperty",
                typeof(object), typeof(Material), typeof(string), typeof(Color), typeof(GameObject));
            _miSetTexture = FindMethod(writeType, "SetMaterialTexture",
                typeof(object), typeof(Material), typeof(string), typeof(string), typeof(GameObject));
            _miSetTextureScale = FindMethod(writeType, "SetMaterialTextureScale",
                typeof(object), typeof(Material), typeof(string), typeof(Vector2), typeof(GameObject));
            _miSetTextureOffset = FindMethod(writeType, "SetMaterialTextureOffset",
                typeof(object), typeof(Material), typeof(string), typeof(Vector2), typeof(GameObject));
            _miSetShader = FindMethod(writeType, "SetMaterialShaderName",
                typeof(object), typeof(Material), typeof(string), typeof(GameObject));

            bool canReadSelection = _fiSelectedMaterial != null || _fiSelectedMaterials != null ||
                (_fiSession != null && _fiSessionSelectedMaterials != null);
            if (!canReadSelection || _fiXmlShaderProperties == null)
            {
                _error = "Material Editor 内部结构已变化（找不到选中材质或 XMLShaderProperties）";
                return;
            }

            _ok = true;
            _error = null;
        }

        static MethodInfo FindMethod(Type type, string name, params Type[] paramTypes)
        {
            return type.GetMethod(name, AnyMember, null, paramTypes, null);
        }

        /// <summary>shader 属性表（名字 + 类型 Float/Color/Texture/Keyword），shader 没有面板定义时返回空表</summary>
        public static List<PropInfo> GetProperties(string shaderName)
        {
            List<PropInfo> result = new List<PropInfo>();
            EnsureInit();
            if (!_ok || _fiXmlShaderProperties == null || string.IsNullOrEmpty(shaderName)) return result;

            try
            {
                IDictionary sorted = _fiXmlShaderProperties.GetValue(null) as IDictionary;
                if (sorted == null || !sorted.Contains(shaderName)) return result;

                IDictionary props = sorted[shaderName] as IDictionary;
                if (props == null) return result;

                foreach (DictionaryEntry entry in props)
                {
                    object data = entry.Value;
                    if (data == null) continue;
                    Type t = data.GetType();
                    FieldInfo fName = t.GetField("Name");
                    FieldInfo fType = t.GetField("Type");
                    if (fName == null || fType == null) continue;

                    PropInfo info;
                    info.Name = fName.GetValue(data) as string;
                    object typeValue = fType.GetValue(data);
                    info.Type = typeValue == null ? "Float" : typeValue.ToString();
                    if (string.IsNullOrEmpty(info.Name)) info.Name = entry.Key as string;
                    if (!string.IsNullOrEmpty(info.Name)) result.Add(info);
                }
            }
            catch (Exception e)
            {
                _error = "读取 shader 属性表失败: " + e.Message;
            }
            return result;
        }

        /// <summary>把面板里的属性名映射成材质上真实存在的属性名（面板存的是不带下划线的名字）</summary>
        public static string ResolveName(Material material, string propName)
        {
            if (material == null || string.IsNullOrEmpty(propName)) return null;
            if (material.HasProperty(propName)) return propName;
            string alt = propName.StartsWith("_") ? propName.Substring(1) : "_" + propName;
            if (material.HasProperty(alt)) return alt;
            return null;
        }

        public static Shader GetShader(string shaderName)
        {
            EnsureInit();
            if (!string.IsNullOrEmpty(shaderName) && _fiLoadedShaders != null)
            {
                try
                {
                    IDictionary dict = _fiLoadedShaders.GetValue(null) as IDictionary;
                    if (dict != null && dict.Contains(shaderName))
                    {
                        object shaderData = dict[shaderName];
                        if (shaderData != null)
                        {
                            FieldInfo f = shaderData.GetType().GetField("Shader");
                            Shader sh = f == null ? null : f.GetValue(shaderData) as Shader;
                            if (sh != null) return sh;
                        }
                    }
                }
                catch (Exception) { }
            }
            return string.IsNullOrEmpty(shaderName) ? null : Shader.Find(shaderName);
        }

        // ---------------- 写回 ----------------

        static bool HasContext
        {
            get { return _ok && CurrentData != null && CurrentGameObject != null; }
        }

        /// <summary>按方法声明类型挑调用目标：UI 方法用 UI 实例，EditService 方法用写回服务</summary>
        static bool TryInvoke(MethodInfo method, params object[] args)
        {
            if (method == null) return false;

            object target = null;
            if (!method.IsStatic)
            {
                target = method.DeclaringType == _uiType ? UiInstance() : EditService();
                if (target == null) return false;
            }

            try { method.Invoke(target, args); return true; }
            catch (Exception) { return false; }
        }

        static void InvokeUI(MethodInfo method, Material material, string propName, object value)
        {
            if (!HasContext || method == null) return;
            // 面板数据写失败时仍会直接写材质
            TryInvoke(method, CurrentData, material, propName, value, CurrentGameObject);
        }

        public static bool ApplyFloat(Material material, string propName, float value)
        {
            if (material == null) return false;
            InvokeUI(_miSetFloat, material, StripPrefix(propName), value);
            string actual = ResolveName(material, propName);
            if (actual == null) return false;
            material.SetFloat(actual, value);
            return true;
        }

        public static bool ApplyColor(Material material, string propName, Color value)
        {
            if (material == null) return false;
            InvokeUI(_miSetColor, material, StripPrefix(propName), value);
            string actual = ResolveName(material, propName);
            if (actual == null) return false;
            material.SetColor(actual, value);
            return true;
        }

        /// <summary>走 Material Editor 的贴图导入接口（会把图存进 UserData 并记进角色卡数据）</summary>
        public static bool ApplyTexture(Material material, string propName, string filePath)
        {
            if (material == null || string.IsNullOrEmpty(filePath)) return false;
            if (!HasContext) return false;
            return TryInvoke(_miSetTexture, CurrentData, material, StripPrefix(propName), filePath, CurrentGameObject);
        }

        public static bool ApplyTextureScale(Material material, string propName, Vector2 scale, Vector2 offset)
        {
            if (material == null) return false;
            string name = StripPrefix(propName);
            bool done = false;
            if (HasContext)
            {
                done |= TryInvoke(_miSetTextureScale, CurrentData, material, name, scale, CurrentGameObject);
                done |= TryInvoke(_miSetTextureOffset, CurrentData, material, name, offset, CurrentGameObject);
            }
            string actual = ResolveName(material, propName);
            if (actual != null)
            {
                if (material.HasProperty(actual + "_ST"))
                {
                    material.SetTextureScale(actual, scale);
                    material.SetTextureOffset(actual, offset);
                    done = true;
                }
            }
            return done;
        }

        public static bool ApplyShader(Material material, string shaderName)
        {
            if (material == null || string.IsNullOrEmpty(shaderName)) return false;
            if (material.shader.name == shaderName) return false;
            if (HasContext) TryInvoke(_miSetShader, CurrentData, material, shaderName, CurrentGameObject);
            Shader shader = GetShader(shaderName);
            if (shader != null && material.shader.name != shaderName) material.shader = shader;
            return true;
        }

        static string StripPrefix(string propName)
        {
            if (!string.IsNullOrEmpty(propName) && propName[0] == '_') return propName.Substring(1);
            return propName;
        }

        internal struct PropInfo
        {
            public string Name;
            public string Type;
        }
    }
}
