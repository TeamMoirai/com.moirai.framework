using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Moirai.Atropos.UI.Contracts;
using UnityEngine;

namespace Moirai.Atropos.UI.Core
{
    /// <summary>
    /// 后端/视图能力查询契约（可选 SPI）：Core 与 UIAccess 经能力接口触达，不引用具体后端类型。
    /// </summary>
    /// <remarks>
    /// 每个接口至少有一个真实后端与一个测试假后端消费；无对应能力的实现不挂接口，调用方按 null/缺失降级。
    /// </remarks>
    public interface IUIViewCamera
    {
        /// <summary>获取后端宿主的 UI 相机；宿主未就绪为 null。</summary>
        Camera Camera { get; }
    }

    /// <summary>
    /// 视图命中查询：判定场景对象是否属于视图（模态豁免、射线过滤用）。
    /// </summary>
    public interface IUIViewHitTesting
    {
        /// <summary>
        /// 判定目标对象是否为视图根自身或其子物体；目标为空返回假。
        /// </summary>
        bool ContainsViewObject(GameObject uiObject);
    }

    /// <summary>
    /// 后端宿主查询：宿主级适配（安全区等）经此触达；宿主未创建为 null。
    /// </summary>
    public interface IUIHostProvider
    {
        /// <summary>获取后端当前宿主；未创建为 null。</summary>
        IUIHost Host { get; }
    }
}
