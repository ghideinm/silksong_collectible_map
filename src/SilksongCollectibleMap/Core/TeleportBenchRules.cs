using System;
using System.Collections.Generic;

namespace SilksongCollectibleMap
{
    /// <summary>
    /// Pure-logic rules for verifying safe bench exit state before executing same-scene or cross-scene teleports.
    /// </summary>
    internal static class TeleportBenchRules
    {
        private static readonly HashSet<string> InactiveStates = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "",
            "Idle",
            "Inactive",
            "Init",
            "Init Idle",
            "Not this bench",
            "State 1",
            "Idle Start Pause",
            "Canceled"
        };

        private static readonly HashSet<string> RestingStates = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Resting",
            "Idle Anim",
            "Sit Idle"
        };

        private static readonly HashSet<string> MapIdleStates = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Open Map",
            "Map Idle"
        };

        private static readonly HashSet<string> TransientStates = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Close Map",
            "Close Anim",
            "Re-enable Pause",
            "Try Craft Tools",
            "Craft Tools Anim",
            "Replenish Tools",
            "Startle Death",
            "Startle First",
            "Start Get Off",
            "Starting Locked",
            "Replenish Tools Non Silent?",
            "Replenish Tools Silently",
            "Regen Silk",
            "Update Map Non Silent?",
            "Update Map Silently",
            "Update Map",
            "Save Game",
            "Save Frame",
            "Rest Burst",
            "Rest Burst New",
            "Pause",
            "Pause 2",
            "Pause 3",
            "Pause Frame",
            "Init Resting",
            "Init Resting 2",
            "Check Start State",
            "Check Start State 2",
            "Kinemetise",
            "Init Tilt",
            "Start Rest",
            "Start Rest Anim",
            "Start Rest NoTween",
            "NoTween Sit",
            "Start Tilt?",
            "Maggoted?",
            "Lifeblood State?",
            "Craw summons check",
            "Craw Summons?",
            "Craw Summons Instant?",
            "Craw Summons In Black",
            "Spawn Craw Summons",
            "Set Custom Wake Up?",
            "First Level?",
            "Start Locked?",
            "Get Off",
            "Regain Control",
            "Tilt translate",
            "Game Paused?",
            "Charm Msg Down",
            "Wait for control?",
            "Reactivate",
            "Get Left",
            "Get Right",
            "Cancel Frame 2"
        };

        public static bool IsHeroReadyAfterBenchExit(
            bool atBench,
            bool controlRelinquished,
            bool acceptingInput,
            bool isDynamicBody)
        {
            return !atBench && !controlRelinquished && acceptingInput && isDynamicBody;
        }

        public static bool IsBenchFsmInactiveState(string stateName)
        {
            return string.IsNullOrEmpty(stateName) || InactiveStates.Contains(stateName);
        }

        public static bool IsBenchFsmRestingState(string stateName)
        {
            return !string.IsNullOrEmpty(stateName) && RestingStates.Contains(stateName);
        }

        public static bool IsBenchFsmMapState(string stateName)
        {
            return !string.IsNullOrEmpty(stateName) && MapIdleStates.Contains(stateName);
        }

        public static bool IsBenchFsmTransientState(string stateName)
        {
            return !string.IsNullOrEmpty(stateName) && TransientStates.Contains(stateName);
        }
    }
}
