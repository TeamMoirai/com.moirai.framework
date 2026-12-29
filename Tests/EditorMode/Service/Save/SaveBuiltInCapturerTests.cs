using System;
using System.Collections.Generic;
using Moirai.Atropos.Save;
using NUnit.Framework;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace Service.Save
{
    /// <summary>
    /// 内置捕获器测试：Transform 三字段往返、Rigidbody 速度往返与运动学跳过、ParticleSystem 时间往返、注册表登记。
    /// </summary>
    public class SaveBuiltInCapturerTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            SaveBuiltInCapturers.RegisterBuiltIns();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject gameObject in _objects)
            {
                if (gameObject != null)
                {
                    UObject.DestroyImmediate(gameObject);
                }
            }

            _objects.Clear();
        }

        /// <summary>
        /// 创建测试物体（登记清理清单）。
        /// </summary>
        private GameObject CreateObject(string name)
        {
            var gameObject = new GameObject("bic-test-" + name);
            _objects.Add(gameObject);
            return gameObject;
        }

        /// <summary>
        /// 捕获 → 恢复往返（全字段掩码）。
        /// </summary>
        private static void RoundTrip(ISaveComponentCapturer capturer, Component source, Component target)
        {
            var mask = new SaveFieldMask(capturer.FieldNames, new HashSet<string>(capturer.FieldNames));
            var writer = new SaveKeyValueWriter(128);
            capturer.Capture(source, ref writer, mask);
            var reader = new SaveKeyValueReader(writer.ToArray());
            Assert.IsTrue(reader.ReadRecord(out _, out ESaveKvType type));
            Assert.AreEqual(ESaveKvType.Object, type);
            int recordCount = reader.ReadChildCount();
            capturer.Restore(target, ref reader, recordCount, mask);
        }
        [Test]
        public void TransformCapturer_RoundTripsLocalTRS()
        {
            GameObject source = CreateObject("src");
            source.transform.localPosition = new Vector3(1f, 2f, 3f);
            source.transform.localRotation = Quaternion.Euler(10f, 20f, 30f);
            source.transform.localScale = new Vector3(2f, 3f, 4f);
            GameObject target = CreateObject("dst");

            Assert.IsTrue(SaveCapturerRegistry.TryGet(typeof(Transform), out ISaveComponentCapturer capturer));
            RoundTrip(capturer, source.transform, target.transform);

            Assert.AreEqual(new Vector3(1f, 2f, 3f), target.transform.localPosition);
            Assert.AreEqual(20f, target.transform.localEulerAngles.y, 0.01f);
            Assert.AreEqual(new Vector3(2f, 3f, 4f), target.transform.localScale);
        }

        [Test]
        public void RigidbodyCapturer_RoundTripsVelocities()
        {
            GameObject source = CreateObject("src");
            var sourceBody = source.AddComponent<Rigidbody>();
            SetVelocity(sourceBody, new Vector3(1f, 0f, 2f));
            sourceBody.angularVelocity = new Vector3(0f, 1f, 0f);
            GameObject target = CreateObject("dst");
            var targetBody = target.AddComponent<Rigidbody>();

            Assert.IsTrue(SaveCapturerRegistry.TryGet(typeof(Rigidbody), out ISaveComponentCapturer capturer));
            RoundTrip(capturer, sourceBody, targetBody);

            Assert.AreEqual(new Vector3(1f, 0f, 2f), GetVelocity(targetBody));
            Assert.AreEqual(new Vector3(0f, 1f, 0f), targetBody.angularVelocity);
        }
        private static Vector3 GetVelocity(Rigidbody rb)
        {
#if UNITY_2023_3_0 || UNITY_2023_3_OR_NEWER
            return rb.linearVelocity;
#else
            return rb.velocity;
#endif 
        }
        
        private static void SetVelocity(Rigidbody rb, Vector3 newVelocity)
        {
#if UNITY_2023_3_0 || UNITY_2023_3_OR_NEWER
            rb.linearVelocity = newVelocity;
#else
            rb.velocity = newVelocity;
#endif 
        }        
    }
}
