using System;
using System.Collections.Generic;
using Moirai.Atropos.Save;
using NUnit.Framework;
using UnityEngine;

namespace Service.Save
{
    /// <summary>
    /// KVT 元素级记录测试：序列/映射/嵌套对象元素的写入-读取往返、null 元素、类型不符跳过、缓冲区边界回归。
    /// </summary>
    public class SaveKeyValueElementTests
    {
        [Test]
        public void Sequence_PrimitiveElements_RoundTrips()
        {
            var writer = new SaveKeyValueWriter(64);
            writer.BeginSequence("items", 4);
            writer.WriteInt32Element(10);
            writer.WriteInt32Element(-20);
            writer.WriteInt32Element(int.MaxValue);
            writer.WriteInt32Element(0);
            writer.EndNested();

            var reader = new SaveKeyValueReader(writer.ToArray());
            Assert.IsTrue(reader.ReadRecord(out ReadOnlySpan<byte> key, out ESaveKvType type));
            Assert.AreEqual("items", System.Text.Encoding.UTF8.GetString(key));
            Assert.AreEqual(ESaveKvType.Sequence, type);
            Assert.AreEqual(4, reader.ReadChildCount());

            var values = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(reader.ReadElement(out ESaveKvType elementType));
                Assert.AreEqual(ESaveKvType.Int32, elementType);
                values.Add(reader.ReadInt32());
            }

            CollectionAssert.AreEqual(new[] { 10, -20, int.MaxValue, 0 }, values);
            Assert.IsFalse(reader.ReadRecord(out _, out _), "序列消费完毕后不应再有记录");
        }
        [Test]
        public void Sequence_NullElement_RoundTrips()
        {
            var writer = new SaveKeyValueWriter(64);
            writer.BeginSequence("names", 3);
            writer.WriteStringElement("a");
            writer.WriteNullElement();
            writer.WriteStringElement("c");
            writer.EndNested();

            var reader = new SaveKeyValueReader(writer.ToArray());
            Assert.IsTrue(reader.ReadRecord(out _, out ESaveKvType type));
            Assert.AreEqual(ESaveKvType.Sequence, type);
            Assert.AreEqual(3, reader.ReadChildCount());

            var values = new string[3];
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(reader.ReadElement(out ESaveKvType elementType));
                if (elementType == ESaveKvType.Null)
                {
                    reader.SkipRecordPayload(); // Null 元素仍带 4B 长度前缀（值=0），须消费保持游标对齐
                    values[i] = null;
                }
                else
                {
                    values[i] = reader.ReadString();
                }
            }

            CollectionAssert.AreEqual(new[] { "a", null, "c" }, values);
        }

        [Test]
        public void Map_StringKeys_NestedObjectValues_RoundTrips()
        {
            var writer = new SaveKeyValueWriter(64);
            writer.BeginMap("stats", 2);

            writer.WriteStringElement("boss");
            writer.BeginNestedObjectElement(2);
            writer.WriteInt32("kills", 5);
            writer.WriteSingle("time", 12.5f);
            writer.EndNested();

            writer.WriteStringElement("minion");
            writer.BeginNestedObjectElement(1);
            writer.WriteInt32("kills", 42);
            writer.EndNested();

            writer.EndNested();

            var reader = new SaveKeyValueReader(writer.ToArray());
            Assert.IsTrue(reader.ReadRecord(out _, out ESaveKvType type));
            Assert.AreEqual(ESaveKvType.Map, type);
            Assert.AreEqual(2, reader.ReadChildCount());

            var result = new Dictionary<string, (int kills, float time)>();
            for (int i = 0; i < 2; i++)
            {
                Assert.IsTrue(reader.ReadElement(out ESaveKvType keyType));
                Assert.AreEqual(ESaveKvType.String, keyType);
                string mapKey = reader.ReadString();

                Assert.IsTrue(reader.ReadElement(out ESaveKvType valueType));
                Assert.AreEqual(ESaveKvType.Object, valueType);
                int fieldCount = reader.ReadChildCount();

                int kills = 0;
                float time = 0f;
                for (int f = 0; f < fieldCount; f++)
                {
                    Assert.IsTrue(reader.ReadRecord(out ReadOnlySpan<byte> fieldKey, out ESaveKvType fieldType));
                    string fieldName = System.Text.Encoding.UTF8.GetString(fieldKey);
                    if (fieldName == "kills" && fieldType == ESaveKvType.Int32)
                    {
                        kills = reader.ReadInt32();
                    }
                    else if (fieldName == "time" && fieldType == ESaveKvType.Single)
                    {
                        time = reader.ReadSingle();
                    }
                    else
                    {
                        reader.SkipRecordPayload();
                    }
                }

                result[mapKey] = (kills, time);
            }

            Assert.AreEqual((5, 12.5f), result["boss"]);
            Assert.AreEqual((42, 0f), result["minion"]);
        }
        [Test]
        public void Element_TypeMismatch_SkipKeepsCursorAligned()
        {
            var writer = new SaveKeyValueWriter(64);
            writer.BeginSequence("items", 3);
            writer.WriteInt32Element(7);
            writer.WriteInt32Element(8);
            writer.WriteInt32Element(9);
            writer.EndNested();

            var reader = new SaveKeyValueReader(writer.ToArray());
            Assert.IsTrue(reader.ReadRecord(out _, out _));
            Assert.AreEqual(3, reader.ReadChildCount());

            var values = new int[3];
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(reader.ReadElement(out ESaveKvType elementType));
                // 模拟元素类型演进为 Int64：不符则跳过载荷，槽位保持默认值
                if (elementType == ESaveKvType.Int64)
                {
                    values[i] = (int)reader.ReadInt64();
                }
                else
                {
                    reader.SkipRecordPayload();
                }
            }

            CollectionAssert.AreEqual(new[] { 0, 0, 0 }, values);
            Assert.IsFalse(reader.ReadRecord(out _, out _), "跳过后游标应与序列末尾对齐");
        }
        [Test]
        public void EmptySequenceAndMap_RoundTrip()
        {
            var writer = new SaveKeyValueWriter(16);
            writer.BeginSequence("empty_seq", 0);
            writer.EndNested();
            writer.BeginMap("empty_map", 0);
            writer.EndNested();

            var reader = new SaveKeyValueReader(writer.ToArray());
            Assert.IsTrue(reader.ReadRecord(out _, out ESaveKvType t1));
            Assert.AreEqual(ESaveKvType.Sequence, t1);
            Assert.AreEqual(0, reader.ReadChildCount());
            Assert.IsTrue(reader.ReadRecord(out _, out ESaveKvType t2));
            Assert.AreEqual(ESaveKvType.Map, t2);
            Assert.AreEqual(0, reader.ReadChildCount());
            Assert.IsFalse(reader.ReadRecord(out _, out _));
        }
    }
}
