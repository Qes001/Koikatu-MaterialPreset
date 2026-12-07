using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace KK_MaterialPreset
{
    internal class PresetFile
    {
        public string Path;
        public string Name;
        public string Note;
        public DateTime Time;
        public long Size;
    }

    /// <summary>材质参数的抓取、序列化（json / txt）、应用</summary>
    internal static class PresetIO
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ---------------- 抓取 ----------------

        public static PresetData Capture(Material material)
        {
            PresetData preset = new PresetData();
            if (material == null) return preset;

            preset.ShaderName = material.shader != null ? material.shader.name : "";
            preset.MaterialName = material.name;
            preset.RenderQueue = material.renderQueue;
            preset.Created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Inv);

            List<MaterialEditorBridge.PropInfo> props = MaterialEditorBridge.GetProperties(preset.ShaderName);
            for (int i = 0; i < props.Count; i++)
            {
                MaterialEditorBridge.PropInfo prop = props[i];
                string actual = MaterialEditorBridge.ResolveName(material, prop.Name);
                if (actual == null) continue;

                if (prop.Type == "Float")
                {
                    preset.Floats[actual] = material.GetFloat(actual);
                }
                else if (prop.Type == "Color")
                {
                    preset.Colors[actual] = material.GetColor(actual);
                }
                else if (prop.Type == "Texture")
                {
                    // 贴图本体不导出，只带 UV 的缩放与偏移
                    if (material.HasProperty(actual + "_ST"))
                    {
                        Vector2 scale = material.GetTextureScale(actual);
                        Vector2 offset = material.GetTextureOffset(actual);
                        preset.TextureUV[actual] = new Vector4(scale.x, scale.y, offset.x, offset.y);
                    }
                }
            }
            return preset;
        }

        // ---------------- 应用 ----------------

        public static int Apply(PresetData preset, Material material, out string message)
        {
            message = null;
            if (preset == null || material == null)
            {
                message = "没有可应用的预设或材质";
                return 0;
            }

            if (!string.IsNullOrEmpty(preset.ShaderName) && material.shader != null &&
                material.shader.name != preset.ShaderName)
            {
                if (!MaterialEditorBridge.ApplyShader(material, preset.ShaderName))
                    message = "着色器切换失败: " + preset.ShaderName;
            }

            int applied = 0;
            foreach (KeyValuePair<string, float> kv in preset.Floats)
            {
                if (MaterialEditorBridge.ApplyFloat(material, kv.Key, kv.Value)) applied++;
            }
            foreach (KeyValuePair<string, Color> kv in preset.Colors)
            {
                if (MaterialEditorBridge.ApplyColor(material, kv.Key, kv.Value)) applied++;
            }
            foreach (KeyValuePair<string, Vector4> kv in preset.TextureUV)
            {
                Vector4 v = kv.Value;
                if (MaterialEditorBridge.ApplyTextureScale(material, kv.Key, new Vector2(v.x, v.y), new Vector2(v.z, v.w))) applied++;
            }
            if (preset.RenderQueue >= 0) material.renderQueue = preset.RenderQueue;

            return applied;
        }

        // ---------------- 贴图打包 ----------------

        /// <summary>把材质上的贴图导出成 png，返回成功张数；preset.TextureFiles 记录属性 → 包内路径</summary>
        public static int CaptureTextures(Material material, PresetData preset, Dictionary<string, byte[]> files)
        {
            if (material == null || preset == null || files == null) return 0;

            int count = 0;
            List<MaterialEditorBridge.PropInfo> props = MaterialEditorBridge.GetProperties(preset.ShaderName);
            if (props.Count == 0 && MaterialPresetPlugin.Log != null)
                MaterialPresetPlugin.Log.LogWarning("shader " + preset.ShaderName + " 没有面板定义，导出包里不会带贴图");
            for (int i = 0; i < props.Count; i++)
            {
                MaterialEditorBridge.PropInfo prop = props[i];
                if (prop.Type != "Texture") continue;

                string actual = MaterialEditorBridge.ResolveName(material, prop.Name);
                if (actual == null || preset.TextureFiles.ContainsKey(actual)) continue;

                Texture texture = material.GetTexture(actual);
                if (texture == null) continue;

                string error;
                byte[] png = TexturePacker.Encode(texture, out error);
                if (png == null)
                {
                    if (MaterialPresetPlugin.Log != null)
                        MaterialPresetPlugin.Log.LogWarning("导出贴图失败 " + actual + ": " + error);
                    continue;
                }

                string entry = "textures/" + SafeFileName(prop.Name) + "_" + count + ".png";
                files[entry] = png;
                preset.TextureFiles[actual] = entry;
                count++;

                if (MaterialPresetPlugin.Log != null)
                    MaterialPresetPlugin.Log.LogInfo("export texture " + actual + " -> " + entry + " (" + png.Length + " bytes)");
            }
            return count;
        }

        public static string BuildPackageName(PresetData preset)
        {
            return BuildFileName(preset, "zip");
        }

        // ---------------- 导出 ----------------

        public static string BuildFileName(PresetData preset, string extension)
        {
            string name = (preset.ShaderName + "_" + preset.MaterialName).Trim();
            char[] bad = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool ok = true;
                for (int b = 0; b < bad.Length; b++)
                    if (bad[b] == c) { ok = false; break; }
                sb.Append(ok && c != ' ' ? c : '_');
            }
            if (sb.Length == 0) sb.Append("preset");
            return sb.ToString() + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", Inv) + "." + extension;
        }

        public static string BuildJson(PresetData preset)
        {
            StringBuilder sb = new StringBuilder(2048);
            sb.Append("{\n");
            sb.Append("  \"format\": \"").Append(PresetData.FormatTag).Append("\",\n");
            sb.Append("  \"version\": ").Append(PresetData.CurrentVersion).Append(",\n");
            sb.Append("  \"shader\": \"").Append(MiniJson.Escape(preset.ShaderName)).Append("\",\n");
            sb.Append("  \"material\": \"").Append(MiniJson.Escape(preset.MaterialName)).Append("\",\n");
            sb.Append("  \"renderQueue\": ").Append(preset.RenderQueue).Append(",\n");
            sb.Append("  \"note\": \"").Append(MiniJson.Escape(preset.Note)).Append("\",\n");
            sb.Append("  \"created\": \"").Append(MiniJson.Escape(preset.Created)).Append("\",\n");

            sb.Append("  \"floats\": {");
            AppendFloatDict(sb, preset.Floats, "    ");
            sb.Append("\n  },\n");

            sb.Append("  \"colors\": {");
            AppendColorDict(sb, preset.Colors, "    ");
            sb.Append("\n  },\n");

            sb.Append("  \"textures\": {");
            AppendVectorDict(sb, preset.TextureUV, "    ");
            sb.Append("\n  },\n");

            // 导出包里的贴图路径（普通 json 为空表）
            sb.Append("  \"textureFiles\": {");
            AppendStringDict(sb, preset.TextureFiles, "    ");
            sb.Append("\n  }\n");

            sb.Append("}\n");
            return sb.ToString();
        }

        public static void WriteJson(PresetData preset, string path)
        {
            File.WriteAllText(path, BuildJson(preset), new UTF8Encoding(false));
        }

        public static void WriteTxt(PresetData preset, string path)
        {
            StringBuilder sb = new StringBuilder(2048);
            sb.Append("# ").Append(PresetData.FormatTag).Append(" v").Append(PresetData.CurrentVersion).Append('\n');
            sb.Append("# shader: ").Append(preset.ShaderName).Append('\n');
            sb.Append("# material: ").Append(preset.MaterialName).Append('\n');
            sb.Append("# renderQueue: ").Append(preset.RenderQueue).Append('\n');
            sb.Append("# created: ").Append(preset.Created).Append('\n');
            sb.Append("# note: ").Append(OneLine(preset.Note)).Append('\n');
            sb.Append('\n');

            sb.Append("[floats]\n");
            foreach (KeyValuePair<string, float> kv in Sorted(preset.Floats))
                sb.Append(kv.Key).Append(" = ").Append(MiniJson.Number(kv.Value)).Append('\n');

            sb.Append("\n[colors]\n");
            foreach (KeyValuePair<string, Color> kv in Sorted(preset.Colors))
            {
                Color c = kv.Value;
                sb.Append(kv.Key).Append(" = ")
                  .Append(MiniJson.Number(c.r)).Append(", ")
                  .Append(MiniJson.Number(c.g)).Append(", ")
                  .Append(MiniJson.Number(c.b)).Append(", ")
                  .Append(MiniJson.Number(c.a)).Append('\n');
            }

            sb.Append("\n[textures]\n");
            foreach (KeyValuePair<string, Vector4> kv in Sorted(preset.TextureUV))
            {
                Vector4 v = kv.Value;
                sb.Append(kv.Key).Append(" = ")
                  .Append(MiniJson.Number(v.x)).Append(", ")
                  .Append(MiniJson.Number(v.y)).Append(", ")
                  .Append(MiniJson.Number(v.z)).Append(", ")
                  .Append(MiniJson.Number(v.w)).Append('\n');
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        // ---------------- 读取 ----------------

        public static PresetData Read(string path)
        {
            if (string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                byte[] data;
                if (!ZipStore.TryReadEntry(path, "preset.json", out data))
                    throw new FormatException("包里没有 preset.json");
                return ParseJson(Encoding.UTF8.GetString(data));
            }

            string text = File.ReadAllText(path, Encoding.UTF8);
            if (text.TrimStart().StartsWith("{")) return ParseJson(text);
            return ReadTxt(text);
        }

        public static PresetData ParseJson(string text)
        {
            // 别人用记事本 / 压缩工具改过的包可能带 BOM
            if (!string.IsNullOrEmpty(text) && text[0] == '\uFEFF') text = text.Substring(1);
            Dictionary<string, object> root = MiniJson.Parse(text) as Dictionary<string, object>;
            if (root == null) throw new FormatException("文件不是有效的 JSON 对象");

            PresetData preset = new PresetData();
            preset.ShaderName = GetString(root, "shader");
            preset.MaterialName = GetString(root, "material");
            preset.Note = GetString(root, "note");
            preset.Created = GetString(root, "created");
            preset.RenderQueue = GetInt(root, "renderQueue", -1);

            Dictionary<string, object> floats = GetDict(root, "floats");
            if (floats != null)
            {
                foreach (KeyValuePair<string, object> kv in floats)
                    preset.Floats[kv.Key] = MiniJson.ToFloat(kv.Value);
            }

            Dictionary<string, object> colors = GetDict(root, "colors");
            if (colors != null)
            {
                foreach (KeyValuePair<string, object> kv in colors)
                {
                    List<object> arr = kv.Value as List<object>;
                    if (arr == null || arr.Count < 3) continue;
                    preset.Colors[kv.Key] = new Color(
                        MiniJson.ToFloat(arr[0]), MiniJson.ToFloat(arr[1]), MiniJson.ToFloat(arr[2]),
                        arr.Count > 3 ? MiniJson.ToFloat(arr[3]) : 1f);
                }
            }

            Dictionary<string, object> textures = GetDict(root, "textures");
            if (textures != null)
            {
                foreach (KeyValuePair<string, object> kv in textures)
                {
                    List<object> arr = kv.Value as List<object>;
                    if (arr == null || arr.Count < 2) continue;
                    preset.TextureUV[kv.Key] = new Vector4(
                        MiniJson.ToFloat(arr[0]), MiniJson.ToFloat(arr[1]),
                        arr.Count > 2 ? MiniJson.ToFloat(arr[2]) : 0f,
                        arr.Count > 3 ? MiniJson.ToFloat(arr[3]) : 0f);
                }
            }

            Dictionary<string, object> textureFiles = GetDict(root, "textureFiles");
            if (textureFiles != null)
            {
                foreach (KeyValuePair<string, object> kv in textureFiles)
                {
                    string file = kv.Value as string;
                    if (!string.IsNullOrEmpty(file)) preset.TextureFiles[kv.Key] = file;
                }
            }
            return preset;
        }

        static PresetData ReadTxt(string text)
        {
            PresetData preset = new PresetData();
            string section = "";

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;

                if (line[0] == '#')
                {
                    string body = line.Substring(1).Trim();
                    int colon = body.IndexOf(':');
                    if (colon <= 0) continue;
                    string key = body.Substring(0, colon).Trim();
                    string value = body.Substring(colon + 1).Trim();
                    if (string.Equals(key, "shader", StringComparison.OrdinalIgnoreCase)) preset.ShaderName = value;
                    else if (string.Equals(key, "material", StringComparison.OrdinalIgnoreCase)) preset.MaterialName = value;
                    else if (string.Equals(key, "note", StringComparison.OrdinalIgnoreCase)) preset.Note = value;
                    else if (string.Equals(key, "created", StringComparison.OrdinalIgnoreCase)) preset.Created = value;
                    else if (string.Equals(key, "renderQueue", StringComparison.OrdinalIgnoreCase))
                    {
                        int q;
                        if (int.TryParse(value, NumberStyles.Integer, Inv, out q)) preset.RenderQueue = q;
                    }
                    continue;
                }

                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    section = line.Substring(1, line.Length - 2).Trim().ToLowerInvariant();
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string name = line.Substring(0, eq).Trim();
                string raw = line.Substring(eq + 1).Trim();
                if (name.Length == 0) continue;

                if (section == "floats")
                {
                    float f;
                    if (float.TryParse(raw, NumberStyles.Float, Inv, out f)) preset.Floats[name] = f;
                }
                else if (section == "colors" || section == "textures")
                {
                    string[] parts = raw.Split(',');
                    float[] v = new float[4];
                    int count = Math.Min(parts.Length, 4);
                    for (int p = 0; p < count; p++)
                        float.TryParse(parts[p].Trim(), NumberStyles.Float, Inv, out v[p]);

                    if (section == "colors")
                        preset.Colors[name] = new Color(v[0], v[1], v[2], count > 3 ? v[3] : 1f);
                    else
                        preset.TextureUV[name] = new Vector4(v[0], v[1], v[2], v[3]);
                }
            }
            return preset;
        }

        // ---------------- 目录 ----------------

        public static List<PresetFile> List(string folder)
        {
            List<PresetFile> files = new List<PresetFile>();
            if (!Directory.Exists(folder)) return files;

            string[] paths = Directory.GetFiles(folder);
            for (int i = 0; i < paths.Length; i++)
            {
                string ext = Path.GetExtension(paths[i]).ToLowerInvariant();
                if (ext != ".json" && ext != ".txt" && ext != ".zip") continue;

                FileInfo info = new FileInfo(paths[i]);
                PresetFile file = new PresetFile();
                file.Path = paths[i];
                file.Name = Path.GetFileName(paths[i]);
                file.Time = info.LastWriteTime;
                file.Size = info.Length;
                try { file.Note = Read(paths[i]).Note; }
                catch (Exception) { file.Note = "<读取失败>"; }
                files.Add(file);
            }
            files.Sort(delegate (PresetFile a, PresetFile b) { return b.Time.CompareTo(a.Time); });
            return files;
        }

        // ---------------- 内部 ----------------

        static string OneLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\r", " ").Replace("\n", " ");
        }

        static List<KeyValuePair<string, T>> Sorted<T>(Dictionary<string, T> dict)
        {
            List<KeyValuePair<string, T>> list = new List<KeyValuePair<string, T>>(dict);
            list.Sort(delegate (KeyValuePair<string, T> a, KeyValuePair<string, T> b)
            {
                return string.CompareOrdinal(a.Key, b.Key);
            });
            return list;
        }

        static void AppendFloatDict(StringBuilder sb, Dictionary<string, float> dict, string indent)
        {
            bool first = true;
            foreach (KeyValuePair<string, float> kv in Sorted(dict))
            {
                sb.Append(first ? "\n" : ",\n").Append(indent)
                  .Append('"').Append(MiniJson.Escape(kv.Key)).Append("\": ").Append(MiniJson.Number(kv.Value));
                first = false;
            }
        }

        static void AppendColorDict(StringBuilder sb, Dictionary<string, Color> dict, string indent)
        {
            bool first = true;
            foreach (KeyValuePair<string, Color> kv in Sorted(dict))
            {
                Color c = kv.Value;
                sb.Append(first ? "\n" : ",\n").Append(indent)
                  .Append('"').Append(MiniJson.Escape(kv.Key)).Append("\": [")
                  .Append(MiniJson.Number(c.r)).Append(", ").Append(MiniJson.Number(c.g)).Append(", ")
                  .Append(MiniJson.Number(c.b)).Append(", ").Append(MiniJson.Number(c.a)).Append(']');
                first = false;
            }
        }

        static void AppendVectorDict(StringBuilder sb, Dictionary<string, Vector4> dict, string indent)
        {
            bool first = true;
            foreach (KeyValuePair<string, Vector4> kv in Sorted(dict))
            {
                Vector4 v = kv.Value;
                sb.Append(first ? "\n" : ",\n").Append(indent)
                  .Append('"').Append(MiniJson.Escape(kv.Key)).Append("\": [")
                  .Append(MiniJson.Number(v.x)).Append(", ").Append(MiniJson.Number(v.y)).Append(", ")
                  .Append(MiniJson.Number(v.z)).Append(", ").Append(MiniJson.Number(v.w)).Append(']');
                first = false;
            }
        }

        static void AppendStringDict(StringBuilder sb, Dictionary<string, string> dict, string indent)
        {
            bool first = true;
            foreach (KeyValuePair<string, string> kv in Sorted(dict))
            {
                sb.Append(first ? "\n" : ",\n").Append(indent)
                  .Append('"').Append(MiniJson.Escape(kv.Key)).Append("\": \"")
                  .Append(MiniJson.Escape(kv.Value)).Append('"');
                first = false;
            }
        }

        static string SafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "texture";
            StringBuilder sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                sb.Append(ok ? c : '_');
            }
            return sb.Length > 40 ? sb.ToString(0, 40) : sb.ToString();
        }

        static string GetString(Dictionary<string, object> dict, string key)
        {
            object v;
            if (!dict.TryGetValue(key, out v) || v == null) return "";
            return v as string ?? v.ToString();
        }

        static int GetInt(Dictionary<string, object> dict, string key, int fallback)
        {
            object v;
            if (!dict.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToInt32(v, Inv); }
            catch (Exception) { return fallback; }
        }

        static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
        {
            object v;
            if (!dict.TryGetValue(key, out v)) return null;
            return v as Dictionary<string, object>;
        }
    }
}
