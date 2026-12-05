namespace Moirai.Atropos.Save
{
    /// <summary>
    /// 写幂等声明（方案 W9.2）：存储后端可选声明自身写入是否幂等。
    /// </summary>
    /// <remarks>
    /// 未实现本接口的后端一律按「不幂等」处理：上层与未来重试器不得对其写入做自动重试（失败即返回明确结果，重试决策归上层）。 <br />
    /// 声明为幂等的前提：同一参数的重复写入与单次写入终态一致（含中断后恢复语义）；本地文件后端经原子替换 / 日志位中转写满足该前提。
    /// </remarks>
    public interface ISaveIdempotentBackend
    {
        /// <summary>写入是否幂等（同一参数重复写入终态一致）。</summary>
        bool IsWriteIdempotent { get; }
    }
}
