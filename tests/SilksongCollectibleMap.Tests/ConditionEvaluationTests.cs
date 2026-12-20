using System.Collections.Generic;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class ConditionEvaluationTests
    {
        private static ConditionRecord BoolCond(string field, bool expected, bool negate = false) => new ConditionRecord
        {
            Negate = negate,
            Groups = new List<List<PdTestRecord>>
            {
                new List<PdTestRecord>
                {
                    new PdTestRecord { Field = field, Type = 0, BoolVal = expected },
                },
            },
        };

        private static ConditionRecord IntCond(string field, int type, int numType, int intVal, bool negate = false) => new ConditionRecord
        {
            Negate = negate,
            Groups = new List<List<PdTestRecord>>
            {
                new List<PdTestRecord>
                {
                    new PdTestRecord { Field = field, Type = type, NumType = numType, IntVal = intVal },
                },
            },
        };

        private static ConditionRecord StrCond(string field, string strVal, bool negate = false) => new ConditionRecord
        {
            Negate = negate,
            Groups = new List<List<PdTestRecord>>
            {
                new List<PdTestRecord>
                {
                    new PdTestRecord { Field = field, Type = 4, StrVal = strVal },
                },
            },
        };

        [Fact]
        public void EvaluateConditionRecords_NullOrEmptyOrNullReader_ReturnsTrue()
        {
            Assert.True(GameStateTracker.EvaluateConditionRecords(null, _ => false));
            Assert.True(GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord>(), _ => false));
            Assert.True(GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { BoolCond("flag", true) }, null));
        }

        [Fact]
        public void EvaluateConditionRecords_UnknownFieldOrEmptyFieldName_DefaultsToTrue()
        {
            Assert.True(GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { BoolCond("missingField", true) }, _ => null));
            Assert.True(GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { BoolCond("", true) }, _ => false));
        }

        [Theory]
        [InlineData(true, true, false, true)]
        [InlineData(false, true, false, false)]
        [InlineData(true, false, false, false)]
        [InlineData(false, false, false, true)]
        [InlineData(true, true, true, false)]
        [InlineData(false, true, true, true)]
        public void EvaluateConditionRecords_BoolTypeAndNegate_EvaluateAccurately(bool actual, bool expected, bool negate, bool result)
        {
            var conds = new List<ConditionRecord> { BoolCond("flag", expected, negate) };
            Assert.Equal(result, GameStateTracker.EvaluateConditionRecords(conds, _ => actual));
        }

        [Theory]
        [InlineData(1, 0, 2, 2, true)]
        [InlineData(1, 0, 1, 2, false)]
        [InlineData(3, 1, 1, 2, true)]
        [InlineData(3, 1, 2, 2, false)]
        [InlineData(3, 2, 1, 2, true)]
        [InlineData(3, 2, 2, 2, false)]
        [InlineData(3, 3, 3, 2, true)]
        [InlineData(3, 3, 2, 2, false)]
        public void EvaluateConditionRecords_IntAndEnumNumTypes_EvaluateAllOperators(
            int testType,
            int numType,
            int actual,
            int expected,
            bool result)
        {
            var conds = new List<ConditionRecord> { IntCond("stage", testType, numType, expected) };
            Assert.Equal(result, GameStateTracker.EvaluateConditionRecords(conds, _ => actual));
        }

        [Theory]
        [InlineData("Bonetown", "Bonetown", false, true)]
        [InlineData("Dock_01", "Bonetown", false, false)]
        [InlineData("Dock_01", "Bonetown", true, true)]
        public void EvaluateConditionRecords_StringType_EvaluatesExactMatch(string actual, string expected, bool negate, bool result)
        {
            var conds = new List<ConditionRecord> { StrCond("respawnScene", expected, negate) };
            Assert.Equal(result, GameStateTracker.EvaluateConditionRecords(conds, _ => actual));
        }

        [Fact]
        public void EvaluateConditionRecords_GroupOrAndIntraGroupAndAndNegate()
        {
            // (a == true && b == 2) || (c == true)
            var cond = new ConditionRecord
            {
                Negate = false,
                Groups = new List<List<PdTestRecord>>
                {
                    new List<PdTestRecord>
                    {
                        new PdTestRecord { Field = "a", Type = 0, BoolVal = true },
                        new PdTestRecord { Field = "b", Type = 1, NumType = 0, IntVal = 2 },
                    },
                    new List<PdTestRecord>
                    {
                        new PdTestRecord { Field = "c", Type = 0, BoolVal = true },
                    },
                },
            };

            Assert.True(GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { cond }, f => f switch { "a" => true, "b" => 2, _ => false }));
            Assert.True(GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { cond }, f => f switch { "a" => false, "b" => 0, _ => true }));
            Assert.False(GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { cond }, f => f switch { "a" => true, "b" => 1, _ => false }));

            // Inverting the OR result with Negate = true
            cond.Negate = true;
            Assert.False(GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { cond }, f => f switch { "a" => true, "b" => 2, _ => false }));
            Assert.True(GameStateTracker.EvaluateConditionRecords(new List<ConditionRecord> { cond }, f => f switch { "a" => true, "b" => 1, _ => false }));
        }

        [Theory]
        [InlineData(0, false, true, false)]
        [InlineData(1, false, false, false)]
        [InlineData(0, true, false, true)]
        [InlineData(2, true, false, true)]
        public void EvaluateConditionRecords_Bone10MultiConditionPair_MatchesRealGameStates(
            int caravanLoc,
            bool blackThreadWorld,
            bool expectNormalCaravanBench,
            bool expectBlackThreadBench)
        {
            var normalCaravan = new List<ConditionRecord>
            {
                IntCond("CaravanTroupeLocation", 3, 1, 0, negate: true),
                BoolCond("blackThreadWorld", true, negate: true),
            };
            var blackThreadBench = new List<ConditionRecord>
            {
                BoolCond("blackThreadWorld", true, negate: false),
            };

            object Read(string f) => f switch
            {
                "CaravanTroupeLocation" => caravanLoc,
                "blackThreadWorld" => blackThreadWorld,
                _ => 0,
            };

            Assert.Equal(expectNormalCaravanBench, GameStateTracker.EvaluateConditionRecords(normalCaravan, Read));
            Assert.Equal(expectBlackThreadBench, GameStateTracker.EvaluateConditionRecords(blackThreadBench, Read));
        }

        [Theory]
        [InlineData(1, true, false)]
        [InlineData(2, false, false)]
        [InlineData(2, true, true)]
        [InlineData(3, true, false)]
        public void EvaluateConditionRecords_CoralJudgeArenaRequiresStageAndBossDefeat(
            int caravanLoc,
            bool defeatedLastJudge,
            bool expected)
        {
            var conds = new List<ConditionRecord>
            {
                IntCond("CaravanTroupeLocation", 3, 1, 2, negate: true),
                BoolCond("defeatedLastJudge", true, negate: false),
            };

            object Read(string f) => f switch
            {
                "CaravanTroupeLocation" => caravanLoc,
                "defeatedLastJudge" => defeatedLastJudge,
                _ => 0,
            };

            Assert.Equal(expected, GameStateTracker.EvaluateConditionRecords(conds, Read));
        }
    }
}
