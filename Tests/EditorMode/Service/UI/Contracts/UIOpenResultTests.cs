using NUnit.Framework;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Tests.EditorMode.Contracts
{
    public sealed class UIOpenResultTests
    {
        [Test]
        public void 构造_成功且有窗口_返回成功与窗口句柄()
        {
            var window = new TestWindow();
            window.Initialize(new UIWindowHandle(7, 3), "Inventory", 1, "UI/Inventory", false, true);

            var result = new UIOpenResult(EUIErrorCode.None, window);

            Assert.IsTrue(result.IsSuccess);
            Assert.AreEqual(EUIErrorCode.None, result.ErrorCode);
            Assert.AreSame(window, result.Window);
            Assert.AreEqual(new UIWindowHandle(7, 3), result.WindowHandle);
        }

        [Test]
        public void 构造_失败且传入窗口_丢弃窗口并返回失败()
        {
            var window = new TestWindow();
            window.Initialize(new UIWindowHandle(7, 3), "Inventory", 1, "UI/Inventory", false, true);

            var result = new UIOpenResult(EUIErrorCode.LoadFailed, window);

            Assert.IsFalse(result.IsSuccess);
            Assert.AreEqual(EUIErrorCode.LoadFailed, result.ErrorCode);
            Assert.IsNull(result.Window);
            Assert.IsFalse(result.WindowHandle.IsValid);
        }

        [Test]
        public void 默认值_没有窗口_返回失败()
        {
            var result = default(UIOpenResult);

            Assert.IsFalse(result.IsSuccess);
            Assert.IsNull(result.Window);
            Assert.IsFalse(result.WindowHandle.IsValid);
        }

        internal sealed class TestWindow : UIWindow
        {
        }
    }
}
