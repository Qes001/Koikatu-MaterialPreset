using System;
using System.Collections.Generic;

namespace KK_MaterialPreset
{
    internal enum UiLanguage
    {
        Chinese,
        English
    }

    internal static class L10n
    {
        private static readonly Dictionary<string, string> English = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "材质参数预设  -  Material Preset", "Material Preset" },
            { "<无着色器>", "<no shader>" },
            { "已 导 出 的 预 设  （{0}）", "EXPORTED PRESETS  ({0})" },
            { "导入", "Import" },
            { "删", "Del" },
            { "（无备注）", "(no note)" },
            { "这里还没有预设文件。点下面的「导出…」生成一个。", "No presets yet. Use Export below to create one." },
            { "当 前 材 质", "CURRENT MATERIAL" },
            { "Material Editor 不可用：", "Material Editor unavailable: " },
            { "还没有选中材质：先在 Material Editor 面板里点开一个材质。", "No material selected. Open one in the Material Editor panel first." },
            { "材质：", "Material: " },
            { "着色器：", "Shader: " },
            { "可导出参数：{0} 项，贴图 {1} 张（导出包能连贴图一起打包）", "Exportable: {0} properties, {1} textures (package includes textures)" },
            { "导出…", "Export…" },
            { "刷新列表", "Refresh" },
            { "打开文件夹", "Open folder" },
            { "帮助", "Help" },
            { "目录：", "Folder: " },
            { "用法说明", "How to use" },
            { "导 出", "EXPORT" },
            { "导 入", "IMPORT" },
            { "注 意", "NOTES" },
            { "1. 在 Material Editor 面板里点开要分享的材质", "1. Open the material you want to share in the Material Editor panel" },
            { "2. 点「导出…」，在弹出的窗口里写备注（可以不写）", "2. Click Export… and add a note in the popup (optional)" },
            { "3. 想连贴图一起给：选「导出包（参数 + 贴图）」", "3. To include textures: choose Package (props + textures)" },
            { "   只要参数：选「导出 JSON」或「导出 TXT」", "   For props only: choose Export JSON or Export TXT" },
            { "4. 文件写到 UserData/MaterialPreset/", "4. Files are written to UserData/MaterialPreset/" },
            { "1. 把对方给的文件放进自己的 UserData/MaterialPreset/", "1. Put the received files into your UserData/MaterialPreset/" },
            { "2. 回到本窗口点「刷新列表」", "2. Come back here and click Refresh" },
            { "3. 在 Material Editor 里选中目标材质", "3. Select the target material in the Material Editor" },
            { "4. 在列表里点对应的「导入」", "4. Click Import on the matching row" },
            { "   zip 包会连贴图一起写回，不需要对方另发图", "   A zip package writes textures back too; no separate files needed" },
            { "· json / txt 只带数值参数和 UV，贴图要靠对方自己的 zipmod", "· json / txt carry props and UV only; textures still come from the other person's zipmod" },
            { "· 「导出包」会把贴图一起打包成 zip，对方导入就能整套复制", "· Package zips the textures in, so importing copies the whole look" },
            { "· 着色器不同时，会先自动切换着色器再写参数", "· If shaders differ, the shader is switched before writing props" },
            { "· 没有 Material Editor 面板定义的着色器导不出参数", "· Shaders without a Material Editor panel definition cannot export props" },
            { "· 只能拖标题栏；鼠标压在窗口上时不会带动下面的模型 / 视角", "· Drag the title bar only; hovering the window will not move the model or camera" },
            { "· 右上角「-」收起、「x」关闭，Ctrl + F9 开关窗口", "· Top-right - collapses, x closes; Ctrl + F9 toggles the window" },
            { "知道了", "Got it" },
            { "导出预设（备注可留空）", "Export preset (note optional)" },
            { "备 注", "NOTE" },
            { "会写进文件，方便对方认出这是什么参数。可以留空。", "Saved into the file so others can recognize it. Leave it blank if you like." },
            { "没有选中的材质", "No material selected" },
            { "这个材质没有可导出的数值参数", "This material has no exportable numeric properties" },
            { "这个材质没有可导出的参数或贴图", "This material has no exportable properties or textures" },
            { "已导出 {0}（{1} 项参数）", "Exported {0} ({1} properties)" },
            { "导出失败：{0}", "Export failed: {0}" },
            { "已导出 {0}（{1} 项参数 + {2} 张贴图）", "Exported {0} ({1} properties + {2} textures)" },
            { "先在 Material Editor 里选中要导入的材质", "Select the target material in the Material Editor first" },
            { "包里没有 preset.json", "The package has no preset.json" },
            { "已导入 {0}：{1} 项参数", "Imported {0}: {1} properties" },
            { " + {0} 张贴图", " + {0} textures" },
            { "（{0}）", "({0})" },
            { "导入失败：{0}", "Import failed: {0}" },
            { "已删除 {0}", "Deleted {0}" },
            { "删除失败：{0}", "Delete failed: {0}" },
            { "打开文件夹失败：{0}（路径：{1}）", "Could not open folder: {0} (path: {1})" }
        };

        internal static UiLanguage Language { get; private set; }

        internal static string Code
        {
            get { return Language == UiLanguage.English ? "en" : "zh"; }
        }

        // XUnity.AutoTranslator 默认忽略以 U+180E 开头的文本；加在最前面避免它把界面英文再翻回中文
        private const string IgnorePrefix = "\u180E";

        internal static string ShortName
        {
            get { return Mark(Language == UiLanguage.English ? "EN" : "中"); }
        }

        internal static string BtnExport
        {
            get { return T("导出…"); }
        }

        internal static string BtnImport
        {
            get { return T("导入"); }
        }

        internal static string BtnDelete
        {
            get { return T("删"); }
        }

        internal static string BtnRefresh
        {
            get { return T("刷新列表"); }
        }

        internal static string BtnOpenFolder
        {
            get { return T("打开文件夹"); }
        }

        internal static string BtnHelp
        {
            get { return T("帮助"); }
        }

        internal static void Load(string code)
        {
            Language = string.Equals(code, "en", StringComparison.OrdinalIgnoreCase)
                ? UiLanguage.English
                : UiLanguage.Chinese;
        }

        internal static void Next()
        {
            Language = Language == UiLanguage.Chinese ? UiLanguage.English : UiLanguage.Chinese;
        }

        internal static string T(string chinese)
        {
            string found;
            if (Language == UiLanguage.English && chinese != null && English.TryGetValue(chinese, out found))
                return Mark(found);
            return Mark(chinese);
        }

        private static string Mark(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (text[0] == IgnorePrefix[0]) return text;
            return IgnorePrefix + text;
        }
    }
}
