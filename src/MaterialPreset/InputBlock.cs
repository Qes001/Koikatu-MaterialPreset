using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace KK_MaterialPreset
{
    /// <summary>
    /// 窗口打开、且鼠标压在我们窗口上（或正在拖标题栏）时，冻结游戏对鼠标的读取。
    ///
    /// 捏人界面 / Studio 旋转模型不是走 EventSystem，而是直接读 Input：
    /// GetMouseButton / GetAxis 算拖动，Input.mousePosition 算位移，
    /// 所以只屏蔽 UI 输入没用，必须把这几项一起挡掉，并且把 mousePosition 冻在同一帧的值上。
    /// </summary>
    internal static class InputBlock
    {
        public static bool Visible;
        public static bool Dragging;
        /// <summary>所有打开的窗口矩形（GUI 坐标，Y 轴朝下）</summary>
        public static readonly List<Rect> Rects = new List<Rect>();
        /// <summary>真实鼠标位置（屏幕坐标，Y 轴朝上），由 get_mousePosition 的后置补丁更新</summary>
        public static Vector3 RawMouse;

        static Vector3 _frozen;
        static bool _hasFrozen;

        public static bool Blocking
        {
            get
            {
                if (!Visible) return false;
                if (Dragging) return true;

                Vector2 gui = new Vector2(RawMouse.x, Screen.height - RawMouse.y);
                for (int i = 0; i < Rects.Count; i++)
                {
                    if (Rects[i].Contains(gui)) return true;
                }
                return false;
            }
        }

        public static void Clear()
        {
            Visible = false;
            Dragging = false;
            Rects.Clear();
            _hasFrozen = false;
        }

        public static bool FreezeMouse(ref Vector3 result)
        {
            if (!Blocking)
            {
                _hasFrozen = false;
                return false;
            }

            if (!_hasFrozen)
            {
                _frozen = RawMouse;
                _hasFrozen = true;
            }

            result = _frozen;
            return true;
        }
    }

    [HarmonyPatch(typeof(Input), "get_mousePosition")]
    internal static class PatchMousePosition
    {
        static bool Prefix(ref Vector3 __result)
        {
            return !InputBlock.FreezeMouse(ref __result);
        }

        static void Postfix(ref Vector3 __result)
        {
            // 前缀跳过原方法时 Blocking 必为真，这里不会把冻结值写回 RawMouse
            if (!InputBlock.Blocking) InputBlock.RawMouse = __result;
        }
    }

    [HarmonyPatch(typeof(Input), "get_mouseScrollDelta")]
    internal static class PatchMouseScrollDelta
    {
        static bool Prefix(ref Vector2 __result)
        {
            if (!InputBlock.Blocking) return true;
            __result = Vector2.zero;
            return false;
        }
    }

    [HarmonyPatch(typeof(Input), "GetMouseButton")]
    internal static class PatchGetMouseButton
    {
        static bool Prefix(ref bool __result)
        {
            if (!InputBlock.Blocking) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Input), "GetMouseButtonDown")]
    internal static class PatchGetMouseButtonDown
    {
        static bool Prefix(ref bool __result)
        {
            if (!InputBlock.Blocking) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Input), "GetMouseButtonUp")]
    internal static class PatchGetMouseButtonUp
    {
        static bool Prefix(ref bool __result)
        {
            if (!InputBlock.Blocking) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Input), "GetAxis")]
    internal static class PatchGetAxis
    {
        static bool Prefix(ref float __result)
        {
            if (!InputBlock.Blocking) return true;
            __result = 0f;
            return false;
        }
    }

    [HarmonyPatch(typeof(Input), "GetAxisRaw")]
    internal static class PatchGetAxisRaw
    {
        static bool Prefix(ref float __result)
        {
            if (!InputBlock.Blocking) return true;
            __result = 0f;
            return false;
        }
    }
}
