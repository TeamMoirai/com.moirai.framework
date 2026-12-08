namespace Moirai.Atropos
{
    /// <summary>
    /// 驱动模式与可控时钟：手动驱动下环境泵空转，由 <see cref="StepFrame"/> 以可控时钟逐帧推进。
    /// </summary>
    /// <remarks>partial 拆分自 <see cref="PlayerLoopDriver"/>——公共 API 零变化（文件级单一职责）。</remarks>
    internal static partial class PlayerLoopDriver
    {
        #region 状态 [STATE]

        private static readonly ManualGameTimeSource s_ManualClock = new ManualGameTimeSource();

        /// <summary>换入可控时钟前的原时间源，换出时归还。</summary>
        private static GameTimeSource s_EngineClock;

        private static bool s_IsManualDrive;

        /// <summary>是否由编辑器更新泵驱动（编辑态 Initialize 时置位）。</summary>
        private static bool s_IsEditorDriven;

        /// <summary>是否处于手动驱动：环境泵空转，帧只由 <see cref="StepFrame"/> 推进。</summary>
        internal static bool IsManualDrive => s_IsManualDrive;

        /// <summary>是否运行在编辑态：没有 PlayerLoop，由编辑器更新泵推进。</summary>
        internal static bool IsEditorDriven => s_IsEditorDriven;

        /// <summary>可控时钟是否正占着 <see cref="GameTime.Handler"/>。</summary>
        internal static bool HasControllableClock => ReferenceEquals(GameTime.Handler, s_ManualClock);

        #endregion

        #region 驱动模式 [DRIVE MODE]

        /// <summary>
        /// 标记编辑态驱动并复位为自动推进（幂等）。
        /// </summary>
        internal static void SetEditorDriven(bool isEditorDriven)
        {
            s_IsEditorDriven = isEditorDriven;
            s_IsManualDrive = false;
        }

        /// <summary>
        /// 切换手动驱动；驱动器在线时同步换入或换出可控时钟（幂等）。
        /// </summary>
        /// <remarks>
        /// 驱动器离线时只记模式不动时间源：框架没在跑，不该冻结别处读到的 <see cref="GameTime"/>； <br />
        /// 换钟推迟到下一次 <see cref="Initialize"/>。
        /// </remarks>
        internal static void SetManualDrive(bool isManual)
        {
            if (s_IsManualDrive == isManual) return;

            s_IsManualDrive = isManual;
            if (!s_IsShutdown) RefreshClock();
        }

        /// <summary>
        /// 推进一帧：可控时钟走字后依次驱动 Fixed → Update → Late，三阶段读同一份时间快照。
        /// </summary>
        /// <remarks>
        /// 手动驱动与编辑器泵共用本入口，调用方须已换入可控时钟。 <br />
        /// FixedUpdate 每步恰好一次，不按步长累积补步。
        /// </remarks>
        internal static void StepFrame(float deltaTime)
        {
            if (s_IsShutdown) return;

            s_ManualClock.Advance(deltaTime);
            DriveFixedUpdateCore();
            DriveUpdateCore();
            DriveLateUpdateCore();
        }

        #endregion

        #region 可控时钟 [CONTROLLABLE CLOCK]

        /// <summary>
        /// 按驱动模式选定时间源：手动驱动或编辑态驱动用可控时钟，其余用引擎时间源。
        /// </summary>
        /// <remarks>
        /// 是否已换入以 <see cref="GameTime.Handler"/> 的实况为准而不另存标志：时间源可被外部整体替换，存下来的标志会脱节。 <br />
        /// 读取 <see cref="GameTime.Handler"/> 会在未装配时懒建默认时间源，保证换入前有可归还的实例。 <br />
        /// 只在驱动器在线时调用：离线切手动模式不动时间源。
        /// </remarks>
        private static void RefreshClock()
        {
            bool needsControllable = s_IsManualDrive || s_IsEditorDriven;
            GameTimeSource current = GameTime.Handler;
            if (needsControllable == ReferenceEquals(current, s_ManualClock)) return;

            if (needsControllable)
            {
                s_EngineClock = current;
                s_ManualClock.SyncTo(current);
                GameTime.Handler = s_ManualClock;
            }
            else
            {
                GameTime.Handler = s_EngineClock ?? GameTime.CreateDefaultHandler();
                s_EngineClock = null;
            }
        }

        /// <summary>
        /// 把可控时钟拨到指定的非缩放时间；未换入可控时钟时无操作。
        /// </summary>
        internal static void SeekControllableClock(double unscaledTime)
        {
            if (ReferenceEquals(GameTime.Handler, s_ManualClock)) s_ManualClock.Seek(unscaledTime);
        }

        #endregion
    }
}
