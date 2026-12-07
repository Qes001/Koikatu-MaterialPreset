using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace KK_MaterialPreset
{
    /// <summary>一份材质参数预设（不含贴图本体，只含着色器与数值参数）</summary>
    internal class PresetData
    {
        public const string FormatTag = "KK_MaterialPreset";
        /// <summary>2 起支持 textureFiles（导出包里带贴图）；读的时候 1 也照旧能认</summary>
        public const int CurrentVersion = 2;

        public string ShaderName = "";
        public string MaterialName = "";
        public int RenderQueue = -1;
        public string Note = "";
        public string Created = "";

        public readonly Dictionary<string, float> Floats = new Dictionary<string, float>();
        public readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>();
        /// <summary>贴图属性的 UV：xy = scale，zw = offset</summary>
        public readonly Dictionary<string, Vector4> TextureUV = new Dictionary<string, Vector4>();
        /// <summary>贴图属性 → 包内 png 路径（只有 .zip 导出包才有，普通 json / txt 为空）</summary>
        public readonly Dictionary<string, string> TextureFiles = new Dictionary<string, string>();

        public int Count { get { return Floats.Count + Colors.Count + TextureUV.Count; } }
        public int TextureCount { get { return TextureFiles.Count; } }
    }

    /// <summary>写 JSON / 读 JSON 用的小工具（只处理本插件自己产出的结构）</summary>
    internal static class MiniJson
    {
        public static string Escape(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        public static string Number(float f)
        {
            return f.ToString("0.#########", CultureInfo.InvariantCulture);
        }

        public static object Parse(string text)
        {
            int i = 0;
            object value = ParseValue(text, ref i);
            return value;
        }

        static void SkipWhite(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        static object ParseValue(string s, ref int i)
        {
            SkipWhite(s, ref i);
            if (i >= s.Length) throw new FormatException("JSON 意外结束");
            char c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return ParseString(s, ref i);
            if (c == 't') { Expect(s, ref i, "true"); return true; }
            if (c == 'f') { Expect(s, ref i, "false"); return false; }
            if (c == 'n') { Expect(s, ref i, "null"); return null; }
            return ParseNumber(s, ref i);
        }

        static void Expect(string s, ref int i, string literal)
        {
            if (i + literal.Length > s.Length || s.Substring(i, literal.Length) != literal)
                throw new FormatException("JSON 解析失败: " + literal);
            i += literal.Length;
        }

        static Dictionary<string, object> ParseObject(string s, ref int i)
        {
            Dictionary<string, object> dict = new Dictionary<string, object>();
            i++; // {
            while (true)
            {
                SkipWhite(s, ref i);
                if (i >= s.Length) throw new FormatException("JSON 对象没有闭合");
                if (s[i] == '}') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                string key = ParseString(s, ref i);
                SkipWhite(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new FormatException("JSON 缺少冒号");
                i++;
                dict[key] = ParseValue(s, ref i);
            }
            return dict;
        }

        static List<object> ParseArray(string s, ref int i)
        {
            List<object> list = new List<object>();
            i++; // [
            while (true)
            {
                SkipWhite(s, ref i);
                if (i >= s.Length) throw new FormatException("JSON 数组没有闭合");
                if (s[i] == ']') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                list.Add(ParseValue(s, ref i));
            }
            return list;
        }

        static string ParseString(string s, ref int i)
        {
            if (s[i] != '"') throw new FormatException("JSON 缺少字符串");
            i++;
            StringBuilder sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 <= s.Length)
                        {
                            sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                            i += 4;
                        }
                        break;
                    default: sb.Append(e); break;
                }
            }
            throw new FormatException("JSON 字符串没有闭合");
        }

        static object ParseNumber(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++;
            if (start == i) throw new FormatException("JSON 数字格式错误");
            return double.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture);
        }

        public static float ToFloat(object value)
        {
            if (value == null) return 0f;
            if (value is double) return (float)(double)value;
            if (value is float) return (float)value;
            if (value is string)
            {
                float f;
                if (float.TryParse((string)value, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) return f;
            }
            return Convert.ToSingle(value, CultureInfo.InvariantCulture);
        }
    }
}
