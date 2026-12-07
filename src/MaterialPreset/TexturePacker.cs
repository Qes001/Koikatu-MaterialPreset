using System;
using UnityEngine;

namespace KK_MaterialPreset
{
    /// <summary>
    /// 贴图 → PNG，PNG → 贴图。
    /// 从 zipmod / abdata 加载的贴图通常不可读，需要先 Blit 到 RenderTexture 再 ReadPixels。
    /// </summary>
    internal static class TexturePacker
    {
        public static byte[] Encode(Texture texture, out string error)
        {
            error = null;
            if (texture == null)
            {
                error = "贴图为空";
                return null;
            }

            // 不判断 isReadable（这个 Unity 版本的 Texture2D 上没有该属性），能编码就编码，
            // 编码失败（贴图不可读）再走 RenderTexture 重采样
            Texture2D source = texture as Texture2D;
            if (source != null)
            {
                try { return source.EncodeToPNG(); }
                catch (Exception) { }
            }

            int width = texture.width;
            int height = texture.height;
            if (width <= 0 || height <= 0)
            {
                error = "贴图尺寸无效";
                return null;
            }

            RenderTexture target = null;
            RenderTexture previous = RenderTexture.active;
            Texture2D readable = null;
            try
            {
                target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                Graphics.Blit(texture, target);
                RenderTexture.active = target;

                readable = new Texture2D(width, height, TextureFormat.ARGB32, false);
                readable.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
                readable.Apply();
                return readable.EncodeToPNG();
            }
            catch (Exception e)
            {
                error = e.Message;
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (readable != null) UnityEngine.Object.Destroy(readable);
            }
        }

        public static Texture2D Decode(byte[] png, string name)
        {
            if (png == null || png.Length == 0) return null;
            Texture2D texture = null;
            try
            {
                texture = new Texture2D(2, 2, TextureFormat.ARGB32, false);
                if (!texture.LoadImage(png))
                {
                    UnityEngine.Object.Destroy(texture);
                    return null;
                }
                texture.name = string.IsNullOrEmpty(name) ? "MaterialPresetTexture" : name;
                return texture;
            }
            catch (Exception)
            {
                if (texture != null) UnityEngine.Object.Destroy(texture);
                return null;
            }
        }
    }
}
