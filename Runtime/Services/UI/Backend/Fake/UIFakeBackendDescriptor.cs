using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Runtime
{
    /// <summary>
    /// 假后端描述符：测试与隔离验证用后端，能力矩阵由构造方指定。
    /// </summary>
    public sealed class UIFakeBackendDescriptor : UIBackendDescriptor
    {
        /// <summary>假后端标识。</summary>
        public const string BACKEND_ID = "fake";

        /// <summary>
        /// 构造假后端描述符。
        /// </summary>
        /// <param name="capabilities">声明的能力矩阵。</param>
        public UIFakeBackendDescriptor(EUIBackendCapability capabilities)
            : base(BACKEND_ID, "Fake", capabilities, 0, 0)
        {
        }
    }
}
