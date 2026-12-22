using System;
using System.Collections.Generic;

namespace SilksongCollectibleMap
{
    /// <summary>
    /// Pure-logic helper for isolating third-party Harmony Postfix exceptions on UnityEngine.UI.Image.set_sprite
    /// (e.g., CustomizerT2DOnly.TrySwap throwing NullReferenceException) and deduplicating warning logs by signature.
    /// </summary>
    internal static class SpriteAssignGuard
    {
        private static readonly char[] LineSeparators = { '\r', '\n' };

        public static string FormatExceptionSignature(Exception ex, string context)
        {
            if (ex == null)
                return string.IsNullOrEmpty(context) ? "null" : context;

            string typeName = ex.GetType().FullName ?? ex.GetType().Name;
            string topFrame = "";
            if (!string.IsNullOrEmpty(ex.StackTrace))
            {
                string[] lines = ex.StackTrace.Split(LineSeparators, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    string trimmed = lines[i].Trim();
                    if (trimmed.Length > 0)
                    {
                        topFrame = trimmed;
                        break;
                    }
                }
            }

            if (topFrame.Length > 140)
                topFrame = topFrame.Substring(0, 140);

            return string.IsNullOrEmpty(topFrame)
                ? $"{typeName}|{context ?? ""}"
                : $"{typeName}|{topFrame}";
        }

        public static bool ShouldLogSignature(HashSet<string> seen, string signature)
        {
            if (seen == null)
                return true;

            string key = string.IsNullOrEmpty(signature) ? "unknown" : signature;
            return seen.Add(key);
        }
    }
}
