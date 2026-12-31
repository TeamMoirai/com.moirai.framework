using System;
using System.Collections;
using System.IO;
using System.Text;
using Cysharp.Threading.Tasks;
using Moirai.Atropos;
using Moirai.Atropos.Save;
using Moirai.Atropos.Tests.EditorMode;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Service.Save
{
    /// <summary>测试专用序列化器：经声明式注册在模块初始化期登记，避免构建期自检把测试类型误判为未注册后端。</summary>
    [RegisterSerializer]
    internal sealed class DescriptorMarkerSerializer : ISaveSerializer
    {
        internal const ushort BACKEND_ID = 4242;

        public ushort BackendId => BACKEND_ID;

        public byte[] Serialize<T>(T data) => Encoding.UTF8.GetBytes("probe:" + typeof(T).Name);

        public T Deserialize<T>(byte[] bytes) => default;
    }

    /// <summary>
    /// 存档块写入的描述符解析回归：<see cref="GameApp.Save"/> 上的实例默认重载必须按
    /// <see cref="SaveDataAttribute"/> 解析后端/数据版本，而不是落回接口原始参数的 JSON/1 默认值。
    /// </summary>
    public class SaveBlockDescriptorRoutingTests
    {
        private const ushort TestBackend = DescriptorMarkerSerializer.BACKEND_ID;
        private const string TestFolder = "DescriptorSlots";

        [Serializable]
        [SaveData("probe", 3, Backend = TestBackend)]
        private sealed class DescriptorProbe
        {
            public int Value;
        }

        [Serializable]
        [SaveData("main", 4, Backend = TestBackend)]
        private sealed class MainProbe
        {
            public int Value;
        }

        private PlainSaveBackend _handler;
        private string _rootPath;

        [SetUp]
        public void SetUp()
        {
            _rootPath = Path.Combine(Path.GetTempPath(), "moirai-save-descriptor-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_rootPath);
            SaveBackend.s_OverrideBasePath = _rootPath;
            _handler = new PlainSaveBackend();
            SaveService.Internal_UseBackend(_handler);
        }

        [TearDown]
        public void TearDown()
        {
            SaveService.Internal_UseBackend(null);
            SaveBackend.s_OverrideBasePath = null;
            try
            {
                if (Directory.Exists(_rootPath))
                {
                    Directory.Delete(_rootPath, true);
                }
            }
            catch (IOException)
            {
                // 临时目录清理失败不影响用例结论
            }
        }

        [UnityTest]
        public IEnumerator SaveBlockAsync_WithDescriptor_UsesDeclaredBackendAndVersion() => AsyncTestSupport.WaitForTask(async () =>
        {
            var data = new DescriptorProbe { Value = 7 };

            // 4 参调用（不显式传 backend/dataVersion）：必须命中友好默认重载并按 [SaveData] 解析
            await GameApp.Save.SaveBlockAsync(data, "slot-direct", "probe", TestFolder);

            SaveBlockInfo[] blocks = _handler.GetBlockInfos("slot-direct", TestFolder);
            Assert.AreEqual(1, blocks.Length, "应只写入一个数据块");
            Assert.AreEqual("probe", blocks[0].Key);
            Assert.AreEqual(TestBackend, blocks[0].Backend, "后端应取 [SaveData.Backend]，不得落到 JSON 默认值");
            Assert.AreEqual(3, blocks[0].DataVersion, "数据版本应取 [SaveData.Version]，不得落到 1");
        });

        [UnityTest]
        public IEnumerator SaveAsync_WithDescriptor_UsesDeclaredBackendAndVersion() => AsyncTestSupport.WaitForTask(async () =>
        {
            var data = new MainProbe { Value = 9 };

            await GameApp.Save.SaveAsync(data, "slot-main", TestFolder);

            SaveBlockInfo[] blocks = _handler.GetBlockInfos("slot-main", TestFolder);
            Assert.AreEqual(1, blocks.Length, "应只写入主数据块");
            Assert.AreEqual(SaveServiceDefaults.MAIN_BLOCK_KEY, blocks[0].Key);
            Assert.AreEqual(TestBackend, blocks[0].Backend);
            Assert.AreEqual(4, blocks[0].DataVersion);
        });
    }
}
