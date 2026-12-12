using System;
using System.Reflection;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public enum UiLanguageMode
    {
        English = 0,
        Chinese = 1,
        Auto = 2
    }

    public enum HoverPreviewMode
    {
        FullCard = 0,
        CompactTooltip = 1,
        Off = 2
    }

    public enum MinimapAnchor
    {
        TopRight = 0,
        TopLeft = 1,
        BottomRight = 2,
        BottomLeft = 3
    }

    public enum MinimapFrameStyle
    {
        ClassicBorder = 0,
        CornerBrackets = 1,
        Frameless = 2
    }

    public enum MinimapMaskQuality
    {
        Balanced = 0,
        Crisp = 1,
        Fast = 2
    }

    /// <summary>
    /// Standard BepInEx ConfigurationManager tag metadata read via reflection
    /// to control F1 display ordering and bilingual display names.
    /// </summary>
    internal sealed class ConfigurationManagerAttributes
    {
        public int? Order;
        public string DispName;
        public bool? IsAdvanced;
    }

    internal static class MapLocale
    {
        private static MethodInfo _currentLangMethod;
        private static bool _langMethodResolved;

        public static bool IsChinese(UiLanguageMode mode)
        {
            if (mode == UiLanguageMode.Chinese) return true;
            if (mode == UiLanguageMode.English) return false;
            return DetectGameChinese();
        }

        private static bool DetectGameChinese()
        {
            try
            {
                if (!_langMethodResolved)
                {
                    _langMethodResolved = true;
                    var langType = Type.GetType("TeamCherry.Localization.Language, TeamCherry.Localization")
                        ?? Type.GetType("TeamCherry.Localization.Language, Assembly-CSharp");
                    _currentLangMethod = langType?.GetMethod("CurrentLanguage", BindingFlags.Public | BindingFlags.Static);
                }
                if (_currentLangMethod != null)
                {
                    object lang = _currentLangMethod.Invoke(null, null);
                    string code = lang?.ToString() ?? "";
                    if (code.Contains("ZH", StringComparison.OrdinalIgnoreCase) ||
                        code.Contains("CN", StringComparison.OrdinalIgnoreCase) ||
                        code.Contains("CHINESE", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                    if (!string.IsNullOrEmpty(code)) return false;
                }
            }
            catch
            {
                // Fall back to system language below
            }

            return Application.systemLanguage == SystemLanguage.ChineseSimplified
                || Application.systemLanguage == SystemLanguage.ChineseTraditional
                || Application.systemLanguage == SystemLanguage.Chinese;
        }

        public static string T(bool zh, string en, string cn) => zh ? cn : en;

        public static string CategoryName(bool zh, string cat) => cat switch
        {
            "core" => T(zh, "Core Upgrade", "核心成长"),
            "relic" => T(zh, "Relic / Key", "遗物/钥匙"),
            "flea" => T(zh, "Lost Flea", "走失跳蚤"),
            "rosary" => T(zh, "Rosary Cache", "一次性念珠"),
            "shards" => T(zh, "Shell Shards", "甲壳碎片"),
            "bench" => T(zh, "Rest Bench", "长椅"),
            _ => T(zh, "Collectible", "收集物"),
        };

        public static string ActLabel(bool zh, int act) => act switch
        {
            3 => T(zh, "Act 3 (Black Thread)", "第三幕（黑丝世界）"),
            2 => T(zh, "Act 2", "第二幕"),
            _ => T(zh, "Act 1", "第一幕"),
        };

        public static string RoomDisplayName(bool zh, RoomRecord r, bool showTechId)
        {
            if (r == null) return "";
            string primary = zh
                ? (!string.IsNullOrEmpty(r.Zh) ? r.Zh : r.En)
                : (!string.IsNullOrEmpty(r.En) ? r.En : r.Zh);
            if (string.IsNullOrEmpty(primary)) primary = r.RawScene;
            return showTechId && !string.IsNullOrEmpty(r.RawScene)
                ? $"{primary} · {r.RawScene}"
                : primary;
        }

        public static string RoomFullHeader(bool zh, RoomRecord r, bool showTechId, bool allowFreeTp)
        {
            if (r == null) return "";
            string primary = zh ? $"{r.Zh} ({r.En})" : $"{r.En} ({r.Zh})";
            if (showTechId && !string.IsNullOrEmpty(r.RawScene))
                primary += $" · {r.RawScene}";
            if (allowFreeTp)
                primary += T(zh, "  ·  Click to Drop", "  ·  点击空降");
            return primary;
        }
    }
}
