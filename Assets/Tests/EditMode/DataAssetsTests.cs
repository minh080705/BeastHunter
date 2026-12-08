using System.Linq;
using BeastHunter.Weapons;
using NUnit.Framework;

namespace BeastHunter.Tests
{
    /// <summary>Asset dữ liệu trong Resources phải đầy đủ (lỗi ở đây = build ra game hỏng).</summary>
    public class DataAssetsTests
    {
        [Test]
        public void WeaponCatalog_HasUniqueWeaponsWithPrefabs()
        {
            var cat = WeaponCatalog.Instance;
            Assert.IsNotNull(cat, "Thiếu Resources/WeaponCatalog.asset");
            Assert.That(cat.weapons.Length, Is.GreaterThan(0));
            Assert.IsTrue(cat.weapons.All(w => w != null), "Có ô vũ khí trống trong catalog");
            var ids = cat.weapons.Select(w => w.id.ToLowerInvariant()).ToArray();
            CollectionAssert.AllItemsAreUnique(ids, "Trùng id vũ khí");
            foreach (var w in cat.weapons)
            {
                Assert.IsNotNull(w.prefab, w.id + ": thiếu prefab");
                Assert.IsNotNull(cat.Find(w.id), w.id);
            }
            Assert.IsNotNull(cat.Default);
        }
    }
}
