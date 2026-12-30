using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public enum UiLanguageMode
    {
        Auto = 0,
        English = 1,
        Chinese = 2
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
    /// to control F1 section headers, display names, descriptions, and display ordering.
    /// </summary>
    internal sealed class ConfigurationManagerAttributes
    {
        public int? Order;
        public string Category;
        public string DispName;
        public string Description;
        public bool? IsAdvanced;
    }

    internal sealed class LocalizedConfigMeta
    {
        public ConfigEntryBase Entry;
        public ConfigurationManagerAttributes Attrs;
        public string CatEn;
        public string CatZh;
        public string NameEn;
        public string NameZh;
        public string DescEn;
        public string DescZh;
    }

    internal static class MapLocale
    {
        private static MethodInfo _currentLangMethod;
        private static bool _langMethodResolved;

        // Cached optional reflection handles for BepInEx ConfigurationManager live language refresh & F1 input isolation
        private const int MaxCfgMgrSearchAttempts = 5;
        private const float CfgMgrSearchRetrySeconds = 2f;
        private static int _cfgMgrSearchAttempts;
        private static float _nextCfgMgrSearchTime;
        private static MonoBehaviour _cfgMgrInstance;
        private static PropertyInfo _cfgMgrDispProp;
        private static Func<bool> _cfgMgrDispGetter;
        private static FieldInfo _cfgMgrAllSettingsField;
        private static MethodInfo _cfgMgrRebuildFilteredMethod;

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

        internal static bool ShouldAttemptConfigManagerSearch(
            bool hasInstance,
            int attempts,
            float now,
            float nextRetryTime)
        {
            if (hasInstance || attempts >= MaxCfgMgrSearchAttempts)
                return false;
            return attempts <= 0 || now >= nextRetryTime;
        }

        internal static Func<bool> CreateDisplayingWindowGetter(object instance, PropertyInfo dispProp)
        {
            if (instance == null || dispProp == null)
                return null;
            MethodInfo getter = dispProp.GetGetMethod(nonPublic: true);
            if (getter == null || getter.ReturnType != typeof(bool) || getter.GetParameters().Length != 0)
                return null;
            try
            {
                return Delegate.CreateDelegate(typeof(Func<bool>), instance, getter, throwOnBindFailure: false) as Func<bool>;
            }
            catch
            {
                return null;
            }
        }

        internal static bool ReadDisplayingWindow(object instance, PropertyInfo dispProp, Func<bool> cachedGetter)
        {
            if (instance == null)
                return false;
            try
            {
                if (cachedGetter != null)
                    return cachedGetter();
                return dispProp != null && dispProp.GetValue(instance) is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        private static void BindConfigManagerInstance(MonoBehaviour mb)
        {
            const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            _cfgMgrInstance = mb;
            var t = mb.GetType();
            _cfgMgrDispProp = t.GetProperty("DisplayingWindow", BF);
            _cfgMgrDispGetter = CreateDisplayingWindowGetter(mb, _cfgMgrDispProp);
            _cfgMgrAllSettingsField = t.GetField("_allSettings", BF);
            _cfgMgrRebuildFilteredMethod = t.GetMethod("BuildFilteredSettingList", BF);
        }

        private static void EnsureConfigManagerResolved()
        {
            if (_cfgMgrInstance != null) return;
            try
            {
                float now = Time.unscaledTime;
                if (!ShouldAttemptConfigManagerSearch(false, _cfgMgrSearchAttempts, now, _nextCfgMgrSearchTime))
                    return;

                _cfgMgrSearchAttempts++;
                _nextCfgMgrSearchTime = now + CfgMgrSearchRetrySeconds;

                var pluginInfos = BepInEx.Bootstrap.Chainloader.PluginInfos;
                if (pluginInfos != null)
                {
                    foreach (var info in pluginInfos.Values)
                    {
                        var inst = info?.Instance;
                        if (inst != null && inst.GetType().FullName == "ConfigurationManager.ConfigurationManager")
                        {
                            BindConfigManagerInstance(inst);
                            return;
                        }
                    }
                }

                foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (mb != null && mb.GetType().FullName == "ConfigurationManager.ConfigurationManager")
                    {
                        BindConfigManagerInstance(mb);
                        break;
                    }
                }
            }
            catch
            {
                // Optional integration: ignore if ConfigurationManager is not installed
            }
        }

        public static bool IsConfigManagerOpen()
        {
            if (_cfgMgrInstance == null)
            {
                EnsureConfigManagerResolved();
                if (_cfgMgrInstance == null) return false;
            }
            return ReadDisplayingWindow(_cfgMgrInstance, _cfgMgrDispProp, _cfgMgrDispGetter);
        }

        /// <summary>
        /// Applies pure single-language (English OR Chinese) headers, display names, and descriptions
        /// to both ConfigurationManagerAttributes and live ConfigurationManager SettingEntryBase rows.
        /// </summary>
        public static void ApplyF1Language(List<LocalizedConfigMeta> metas, bool zh, bool refreshOpenWindow)
        {
            if (metas == null || metas.Count == 0) return;

            var byEntry = new Dictionary<ConfigEntryBase, LocalizedConfigMeta>(metas.Count);
            for (int i = 0; i < metas.Count; i++)
            {
                var m = metas[i];
                m.Attrs.Category = zh ? m.CatZh : m.CatEn;
                m.Attrs.DispName = zh ? m.NameZh : m.NameEn;
                m.Attrs.Description = zh ? m.DescZh : m.DescEn;
                if (m.Entry != null) byEntry[m.Entry] = m;
            }

            if (!refreshOpenWindow) return;

            EnsureConfigManagerResolved();
            if (_cfgMgrInstance == null || _cfgMgrAllSettingsField == null) return;

            try
            {
                const BindingFlags BF = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                if (_cfgMgrAllSettingsField.GetValue(_cfgMgrInstance) is IEnumerable allSettings)
                {
                    bool anyChanged = false;
                    foreach (object setting in allSettings)
                    {
                        if (setting == null) continue;
                        var st = setting.GetType();
                        var entryProp = st.GetProperty("Entry", BF);
                        if (entryProp?.GetValue(setting) is ConfigEntryBase ceb && byEntry.TryGetValue(ceb, out var meta))
                        {
                            st.GetProperty("Category", BF)?.SetValue(setting, meta.Attrs.Category);
                            st.GetProperty("DispName", BF)?.SetValue(setting, meta.Attrs.DispName);
                            st.GetProperty("Description", BF)?.SetValue(setting, meta.Attrs.Description);
                            anyChanged = true;
                        }
                    }
                    if (anyChanged)
                    {
                        _cfgMgrRebuildFilteredMethod?.Invoke(_cfgMgrInstance, null);
                    }
                }
            }
            catch
            {
                // Keep plugin completely resilient against any third-party ConfigurationManager version
            }
        }

        public static string T(bool zh, string en, string cn) => zh ? cn : en;

        public static string CategoryName(bool zh, string cat) => cat switch
        {
            "core" => T(zh, "Core", "核心"),
            "relic" => T(zh, "Relic", "遗物"),
            "flea" => T(zh, "Flea", "跳蚤"),
            "rosary" => T(zh, "Rosary", "念珠"),
            "shards" => T(zh, "Shards", "碎片"),
            "bench" => T(zh, "Bench", "长椅"),
            "quest" => T(zh, "Quest", "任务"),
            "poi" => T(zh, "Landmark", "设施"),
            "marker" => T(zh, "Marker", "自插图钉"),
            "cocoon" => T(zh, "Cocoon", "丝茧"),
            _ => T(zh, "Item", "收集物"),
        };

        public static string ActLabel(bool zh, int act) => act switch
        {
            3 => T(zh, "Act 3", "第三幕"),
            2 => T(zh, "Act 2", "第二幕"),
            _ => T(zh, "Act 1", "第一幕"),
        };

        private static readonly Dictionary<string, string> NativeZoneNameOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static void RegisterNativeZoneFallback(string sceneLower, string localizedZoneName)
        {
            if (string.IsNullOrEmpty(sceneLower) || string.IsNullOrEmpty(localizedZoneName)) return;
            NativeZoneNameOverrides[sceneLower] = localizedZoneName;
        }

        public static string RoomDisplayName(bool zh, RoomRecord r, bool showTechId)
        {
            if (r == null) return "";
            string primary = zh
                ? (!string.IsNullOrEmpty(r.Zh) ? r.Zh : r.En)
                : (!string.IsNullOrEmpty(r.En) ? r.En : r.Zh);

            // For future DLC scenes that fell into OtherZone, prefer the live official localized zone name from GameMap
            if ((string.IsNullOrEmpty(primary) || primary == "其他区域" || primary == "Other") &&
                !string.IsNullOrEmpty(r.SceneLower) &&
                NativeZoneNameOverrides.TryGetValue(r.SceneLower, out string nativeName) &&
                !string.IsNullOrEmpty(nativeName))
            {
                primary = nativeName;
            }

            if (string.IsNullOrEmpty(primary)) primary = r.RawScene;
            return showTechId && !string.IsNullOrEmpty(r.RawScene)
                ? $"{primary} · {r.RawScene}"
                : primary;
        }
    }
}
