using System.Linq;
using BeastHunter.Game;
using NUnit.Framework;
using UnityEngine;

namespace BeastHunter.Tests
{
    /// <summary>Bảng màn (Resources/LevelDatabase.asset) + công thức đạn / độ khó trong HuntLevels.</summary>
    public class HuntLevelsTests
    {
        [SetUp] public void Fresh() => HuntLevels.Reload();

        [Test]
        public void Database_LoadsFromResources()
        {
            var db = Resources.Load<LevelDatabase>(LevelDatabase.ResourceName);
            Assert.IsNotNull(db, "Thiếu Assets/Resources/LevelDatabase.asset");
            Assert.That(db.levels.Length, Is.GreaterThanOrEqualTo(3), "Cần ít nhất 3 màn (màn lặp lấy 3 màn cuối)");
            Assert.AreEqual(db.levels.Length, HuntLevels.All.Length);
        }

        [Test]
        public void EveryLevel_HasSaneValues()
        {
            for (int i = 0; i < HuntLevels.All.Length; i++)
            {
                var d = HuntLevels.All[i];
                string at = $"màn {i + 1} ({d.title})";
                Assert.IsFalse(string.IsNullOrWhiteSpace(d.title), at + ": thiếu tên");
                Assert.That(d.killGoal, Is.GreaterThan(0), at);
                Assert.That(d.ammo, Is.GreaterThanOrEqualTo(d.killGoal), at + ": đạn ít hơn số thú");
                Assert.That(d.minAlive, Is.LessThanOrEqualTo(d.maxAlive), at);
                if (d.far > 0) Assert.That(d.near, Is.LessThan(d.far), at + ": near ≥ far");
                if (d.HasBoss) Assert.That(d.bossAfter, Is.LessThan(d.killGoal), at + ": bossAfter phải < killGoal");
                if (d.predatorsOnly) Assert.That(d.boars + d.bears, Is.GreaterThan(0), at + ": predatorsOnly mà không có thú săn mồi");
                else Assert.That(d.deer + d.horse + d.tiger, Is.GreaterThan(0), at + ": không có loài nào để thả");
                Assert.That(d.edgeChance, Is.LessThanOrEqualTo(1f), at);
            }
        }

        [Test]
        public void FirstLevel_IsTutorial_AndOnlyOne()
        {
            Assert.IsTrue(HuntLevels.All[0].tutorial);
            Assert.AreEqual(1, HuntLevels.All.Count(l => l.tutorial));
        }

        [TestCase(0, 5f)]
        [TestCase(9, 3f)]
        [TestCase(30, 3f)]
        public void AmmoRatio_DropsFrom5To3(int index, float expected) =>
            Assert.AreEqual(expected, HuntLevels.AmmoRatio(index), 1e-4f);

        [Test]
        public void AmmoFor_CountsBossAndPredators()
        {
            Assert.AreEqual(15, HuntLevels.AmmoFor(new LevelDef { killGoal = 3 }, 5f));
            // 2 thú thường + Hổ Chúa (3 phần) = 5 phần × 4
            Assert.AreEqual(20, HuntLevels.AmmoFor(new LevelDef { killGoal = 3, bossAfter = 2 }, 4f));
            // + 1 lợn lòi (1 phần) + 1 gấu (2 phần)
            Assert.AreEqual(18, HuntLevels.AmmoFor(new LevelDef { killGoal = 3, boars = 1, bears = 1 }, 3f));
            // chỉ thú săn mồi: 1.5 phần / con
            Assert.AreEqual(14, HuntLevels.AmmoFor(new LevelDef { killGoal = 3, boars = 1, predatorsOnly = true }, 3f));
        }

        [Test]
        public void FleeSpeed_And_Stay_EaseEarlyLevels()
        {
            Assert.AreEqual(0.4f, HuntLevels.FleeSpeedFor(0), 1e-4f);
            Assert.AreEqual(1f, HuntLevels.FleeSpeedFor(9), 1e-4f);
            Assert.IsTrue(HuntLevels.StayFor(4));
            Assert.IsFalse(HuntLevels.StayFor(5));
            Assert.AreEqual(HuntLevels.FleeSpeedFor(0), HuntLevels.All[0].fleeSpeed, 1e-4f);
        }

        [Test]
        public void LevelsAfterTable_LoopLastThree_WithMoreAnimals()
        {
            int n = HuntLevels.All.Length;
            var first = HuntLevels.Get(n);
            var src = HuntLevels.All[n - 3];
            Assert.AreEqual(src.title, first.title);
            Assert.AreEqual(src.killGoal + 1, first.killGoal);
            Assert.AreEqual(HuntLevels.AmmoFor(first, HuntLevels.AmmoRatio(n)), first.ammo);
            Assert.AreEqual(src.killGoal + 2, HuntLevels.Get(n + 3).killGoal);
        }

        [Test]
        public void Mission_TextIsSimpleEnglish()
        {
            Assert.AreEqual("HUNT 3 ANIMALS", HuntLevels.Mission(new LevelDef { killGoal = 3 }));
            Assert.AreEqual("HUNT 1 ANIMAL", HuntLevels.Mission(new LevelDef { killGoal = 1 }));
            Assert.AreEqual("HUNT 2 ANIMALS\nTHEN THE BOSS TIGER", HuntLevels.Mission(new LevelDef { killGoal = 3, bossAfter = 2 }));
            Assert.AreEqual("STOP 3 BOARS", HuntLevels.Mission(new LevelDef { killGoal = 3, boars = 1, predatorsOnly = true }));
            foreach (var d in HuntLevels.All)
                Assert.AreEqual(HuntLevels.Mission(d), HuntLevels.Mission(d).ToUpperInvariant(), d.title);
        }

        [Test]
        public void Weight_PredatorsAreSpawnedSeparately()
        {
            var d = new LevelDef { deer = 0.7f };
            Assert.AreEqual(0.7f, d.Weight("Deer"));
            Assert.AreEqual(0f, d.Weight("Boar"));
            Assert.AreEqual(0f, d.Weight("Bear"));
        }
    }
}
