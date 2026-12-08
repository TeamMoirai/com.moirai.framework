using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Moirai.Atropos.UI.FairyGUI.Samples
{
    /// <summary>
    /// 登录结果。
    /// </summary>
    public enum ELoginResult
    {
        /// <summary>登录成功。</summary>
        Success,

        /// <summary>账号非法。</summary>
        InvalidAccount,

        /// <summary>密码非法。</summary>
        InvalidPassword,

        /// <summary>远端认证失败。</summary>
        AuthFailed,
    }

    /// <summary>
    /// MVP · Model：登录领域规则与模拟远端认证。
    /// </summary>
    /// <remarks>
    /// 纯 C# 类型，不依赖任何 Unity 类型，可脱离引擎独立单元测试——这是 MVP 的核心收益。
    /// </remarks>
    public sealed class LoginModel
    {
        private const int ACCOUNT_MIN_LENGTH = 4;
        private const int PASSWORD_MIN_LENGTH = 6;

        /// <summary>模拟服务器判定：账号 moirai 且密码 123456 才通过。</summary>
        private const string MOCK_ACCOUNT = "moirai";

        /// <summary>模拟服务器判定密码。</summary>
        private const string MOCK_PASSWORD = "123456";

        /// <summary>
        /// 本地校验：账号与密码格式是否合法。
        /// </summary>
        /// <param name="account">账号。</param>
        /// <param name="password">密码。</param>
        /// <returns>校验结果；合法为 <see cref="ELoginResult.Success"/>。</returns>
        public ELoginResult Validate(string account, string password)
        {
            if (string.IsNullOrWhiteSpace(account) || account.Length < ACCOUNT_MIN_LENGTH)
            {
                return ELoginResult.InvalidAccount;
            }

            if (string.IsNullOrWhiteSpace(password) || password.Length < PASSWORD_MIN_LENGTH)
            {
                return ELoginResult.InvalidPassword;
            }

            return ELoginResult.Success;
        }

        /// <summary>
        /// 模拟远端认证：延迟 800ms 后按 mock 口令判定。
        /// </summary>
        /// <param name="account">账号。</param>
        /// <param name="password">密码。</param>
        /// <param name="cancellationToken">取消令牌。</param>
        /// <returns>认证结果。</returns>
        public async UniTask<ELoginResult> AuthAsync(string account, string password,
            CancellationToken cancellationToken)
        {
            await UniTask.Delay(800, DelayType.DeltaTime, PlayerLoopTiming.Update, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return ELoginResult.AuthFailed;
            }

            return string.Equals(account, MOCK_ACCOUNT, StringComparison.Ordinal)
                && string.Equals(password, MOCK_PASSWORD, StringComparison.Ordinal)
                ? ELoginResult.Success
                : ELoginResult.AuthFailed;
        }
    }
}
