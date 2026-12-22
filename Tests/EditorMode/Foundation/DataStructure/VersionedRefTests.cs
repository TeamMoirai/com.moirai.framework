using Moirai.Atropos;
using NUnit.Framework;

namespace Foundation.DataStructure
{
    /// <summary>
    /// <see cref="VersionedRef{T}"/> 与 <see cref="VersionedObjectTable{T}"/> 单元测试：版本校验、失效清引用、槽位复用防 ABA。
    /// </summary>
    public class VersionedRefTests
    {
        private sealed class Payload
        {
            public int Value;
        }

        [Test]
        public void Add_TryGet_ReturnsStoredObject_AndTracksCount()
        {
            var table = new VersionedObjectTable<Payload>();
            var payload = new Payload { Value = 7 };

            VersionedRef<Payload> reference = table.Add(payload);

            Assert.AreEqual(1, table.Count);
            Assert.IsTrue(reference.IsAlive);
            Assert.IsTrue(reference.TryGet(out Payload got));
            Assert.AreSame(payload, got);
            Assert.AreSame(payload, table.TryGet(reference, out Payload viaTable) ? viaTable : null);
        }

        [Test]
        public void Remove_InvalidatesReference_AndClearsOnRead()
        {
            var table = new VersionedObjectTable<Payload>();
            VersionedRef<Payload> reference = table.Add(new Payload());

            Assert.IsTrue(table.Remove(reference));
            Assert.AreEqual(0, table.Count);
            Assert.IsFalse(table.Remove(reference), "重复移除陈旧引用应返回 false");
            Assert.IsFalse(reference.TryGet(out Payload got));
            Assert.IsNull(got);
            Assert.IsFalse(reference.IsAlive);
        }

        [Test]
        public void SlotReuse_IncrementsVersion_OldReferenceStaysDead()
        {
            var table = new VersionedObjectTable<Payload>();
            VersionedRef<Payload> first = table.Add(new Payload());
            Assert.IsTrue(table.Remove(first));

            var replacement = new Payload { Value = 42 };
            VersionedRef<Payload> second = table.Add(replacement);

            Assert.IsFalse(first.TryGet(out _), "槽位复用后旧引用必须失效（防 ABA）");
            Assert.IsFalse(first.IsAlive);
            Assert.IsTrue(second.TryGet(out Payload got));
            Assert.AreSame(replacement, got);
            Assert.AreEqual(1, table.Count);
        }

        [Test]
        public void Clear_InvalidatesAllReferences()
        {
            var table = new VersionedObjectTable<Payload>();
            VersionedRef<Payload> a = table.Add(new Payload());
            VersionedRef<Payload> b = table.Add(new Payload());

            table.Clear();

            Assert.AreEqual(0, table.Count);
            Assert.IsFalse(a.TryGet(out _));
            Assert.IsFalse(b.TryGet(out _));
        }

        [Test]
        public void DefaultReference_IsNotAlive()
        {
            VersionedRef<Payload> none = VersionedRef<Payload>.None;

            Assert.IsFalse(none.IsAlive);
            Assert.IsFalse(none.TryGet(out _));
        }
    }
}
