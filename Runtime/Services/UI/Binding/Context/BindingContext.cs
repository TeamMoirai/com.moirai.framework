using System;
using System.Collections.Generic;
using Moirai.Atropos.UI.Contracts;

namespace Moirai.Atropos.UI.Binding
{
    /// <summary>
    /// 绑定上下文：持有全部绑定生命周期，Dispose 成对退订；重复 Dispose 空操作。
    /// </summary>
    /// <remarks>
    /// BindingContext 随窗口打开创建，关闭/停放时成对解绑。
    /// </remarks>
    public sealed class BindingContext : IBindingScope
    {
        /// <summary>绑定句柄列表。</summary>
        private readonly List<IDisposable> _bindings = new List<IDisposable>(16);

        /// <summary>是否已释放。</summary>
        private bool _disposed;

        /// <summary>可选诊断计数器。</summary>
        private readonly UIBindingDiagnostics _diagnostics;

        /// <summary>
        /// 构造绑定上下文。
        /// </summary>
        public BindingContext(UIBindingDiagnostics diagnostics = null)
        {
            _diagnostics = diagnostics;
        }

        /// <summary>获取绑定诊断计数器；未注入时为 <c>null</c>。</summary>
        public UIBindingDiagnostics Diagnostics => _diagnostics;

        /// <summary>获取当前活跃绑定数。</summary>
        public int BindingCount => _bindings.Count;

        /// <inheritdoc />
        public bool IsDisposed => _disposed;

        /// <summary>获取或设置本地化提供器；空值保持源字符串。</summary>
        public ILocalizationProvider Localization { get; set; }

        /// <summary>获取或设置集合绑定增量落地器；空值时生成代码回退到 SetItemCount 水位语义。</summary>
        public ICollectionBindDispatcher CollectionDispatcher { get; set; }

        /// <summary>
        /// 解析字符串本地化键。
        /// </summary>
        public string ResolveLocalized(string value)
        {
            return Localization?.Get(value) ?? value;
        }

        /// <summary>
        /// 建立单向属性绑定：绑定即应用初始值，源等值去重变化经目标访问器增量写入。
        /// </summary>
        /// <typeparam name="TSource">源可观察属性类型。</typeparam>
        /// <typeparam name="TTarget">目标类型。</typeparam>
        /// <typeparam name="TValue">值类型。</typeparam>
        /// <param name="source">源可观察属性。</param>
        /// <param name="target">目标。</param>
        /// <param name="sourceAccessor">源访问器。</param>
        /// <param name="targetAccessor">目标访问器。</param>
        /// <returns>绑定句柄。</returns>
        public IDisposable Bind<TSource, TTarget, TValue>(TSource source, TTarget target,
            BindingAccessor<TSource, TValue> sourceAccessor, BindingAccessor<TTarget, TValue> targetAccessor)
            where TSource : class, IReadOnlyObservableProperty<TValue>
            where TTarget : class
        {
            ThrowIfDisposed();
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (!sourceAccessor.IsValid || !targetAccessor.IsValid)
            {
                throw new ArgumentException("UIBIND006: 绑定访问器读写委托不齐备。");
            }

            targetAccessor.Set(target, sourceAccessor.Get(source));
            var subscription = source.Subscribe(value => targetAccessor.Set(target, value));
            Register(subscription);
            if (_diagnostics != null)
            {
                _diagnostics.PropertyBindCount++;
            }

            return subscription;
        }

        /// <summary>
        /// 建立强类型转换绑定：源值与目标类型不同时，经转换器写入初始值与增量变化。
        /// </summary>
        /// <typeparam name="TSource">源可观察属性类型。</typeparam>
        /// <typeparam name="TTarget">目标类型。</typeparam>
        /// <typeparam name="TSourceValue">源值类型。</typeparam>
        /// <typeparam name="TTargetValue">目标值类型。</typeparam>
        /// <param name="source">源可观察属性。</param>
        /// <param name="target">目标。</param>
        /// <param name="sourceAccessor">源访问器。</param>
        /// <param name="targetAccessor">目标访问器。</param>
        /// <param name="converter">源值到目标值的转换器。</param>
        /// <returns>绑定句柄。</returns>
        public IDisposable Bind<TSource, TTarget, TSourceValue, TTargetValue>(
            TSource source, TTarget target,
            BindingAccessor<TSource, TSourceValue> sourceAccessor,
            BindingAccessor<TTarget, TTargetValue> targetAccessor,
            IBindingConverter<TSourceValue, TTargetValue> converter)
            where TSource : class, IReadOnlyObservableProperty<TSourceValue>
            where TTarget : class
        {
            ThrowIfDisposed();
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (converter == null)
            {
                throw new ArgumentNullException(nameof(converter));
            }

            if (!sourceAccessor.IsValid || !targetAccessor.IsValid)
            {
                throw new ArgumentException("UIBIND006: 绑定访问器读写委托不齐备。");
            }

            targetAccessor.Set(target, converter.Convert(sourceAccessor.Get(source)));
            var subscription = source.Subscribe(
                value => targetAccessor.Set(target, converter.Convert(value)));
            Register(subscription);
            if (_diagnostics != null)
            {
                _diagnostics.PropertyBindCount++;
            }

            return subscription;
        }

        /// <summary>
        /// 建立命令绑定：绑定即应用初始 CanExecute，可执行性变化增量应用。
        /// </summary>
        /// <typeparam name="TTarget">目标类型。</typeparam>
        /// <param name="target">目标。</param>
        /// <param name="command">UI 命令。</param>
        /// <param name="applyCanExecute">CanExecute 应用器（如按钮 SetInteractable）。</param>
        /// <returns>绑定句柄；无应用器时为空句柄。</returns>
        public IDisposable BindCommand<TTarget>(TTarget target, IUICommand command,
            Action<TTarget, bool> applyCanExecute = null) where TTarget : class
        {
            ThrowIfDisposed();
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            if (applyCanExecute == null)
            {
                return EmptySubscription.Instance;
            }

            applyCanExecute(target, command.CanExecute);
            var subscription = new CommandSubscription<TTarget>(target, command, applyCanExecute);
            Register(subscription);
            if (_diagnostics != null)
            {
                _diagnostics.CommandBindCount++;
            }

            return subscription;
        }

        /// <summary>
        /// 建立集合绑定：结构化变更增量转发到应用器。
        /// </summary>
        /// <typeparam name="TTarget">目标类型。</typeparam>
        /// <typeparam name="TItem">项类型。</typeparam>
        /// <param name="target">目标。</param>
        /// <param name="list">可观察列表。</param>
        /// <param name="applyChange">变更应用器。</param>
        /// <returns>绑定句柄。</returns>
        public IDisposable BindCollection<TTarget, TItem>(TTarget target, ObservableList<TItem> list,
            Action<TTarget, CollectionChange<TItem>> applyChange) where TTarget : class
        {
            ThrowIfDisposed();
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            if (list == null)
            {
                throw new ArgumentNullException(nameof(list));
            }

            if (applyChange == null)
            {
                throw new ArgumentNullException(nameof(applyChange));
            }

            var subscription = new CollectionSubscription<TTarget, TItem>(target, list, applyChange,
                _diagnostics);
            Register(subscription);
            if (_diagnostics != null)
            {
                _diagnostics.CollectionBindCount++;
            }

            return subscription;
        }

        /// <inheritdoc />
        public void Register(IDisposable binding)
        {
            ThrowIfDisposed();
            if (binding != null)
            {
                _bindings.Add(binding);
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            for (var i = _bindings.Count - 1; i >= 0; i--)
            {
                if (_diagnostics != null)
                {
                    _diagnostics.UnbindCount++;
                }

                _bindings[i].Dispose();
            }

            _bindings.Clear();
        }

        /// <summary>
        /// 已释放后拒绝新绑定。
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(BindingContext), "UIBIND007: 绑定上下文已释放。");
            }
        }

        /// <summary>
        /// 命令绑定订阅：CanExecuteChanged 增量应用。
        /// </summary>
        /// <typeparam name="TTarget">目标类型。</typeparam>
        private sealed class CommandSubscription<TTarget> : IDisposable
        {
            /// <summary>目标。</summary>
            private readonly TTarget _target;

            /// <summary>命令。</summary>
            private readonly IUICommand _command;

            /// <summary>应用器。</summary>
            private readonly Action<TTarget, bool> _apply;

            /// <summary>
            /// 构造命令订阅。
            /// </summary>
            /// <param name="target">目标。</param>
            /// <param name="command">命令。</param>
            /// <param name="apply">应用器。</param>
            public CommandSubscription(TTarget target, IUICommand command, Action<TTarget, bool> apply)
            {
                _target = target;
                _command = command;
                _apply = apply;
                _command.CanExecuteChanged += OnChanged;
            }

            /// <summary>
            /// 退订。
            /// </summary>
            public void Dispose()
            {
                _command.CanExecuteChanged -= OnChanged;
            }

            /// <summary>
            /// 增量应用。
            /// </summary>
            private void OnChanged()
            {
                _apply(_target, _command.CanExecute);
            }
        }

        /// <summary>
        /// 集合绑定订阅：结构化变更增量转发。
        /// </summary>
        /// <typeparam name="TTarget">目标类型。</typeparam>
        /// <typeparam name="TItem">项类型。</typeparam>
        private sealed class CollectionSubscription<TTarget, TItem> : IDisposable
        {
            /// <summary>目标。</summary>
            private readonly TTarget _target;

            /// <summary>源列表。</summary>
            private readonly ObservableList<TItem> _list;

            /// <summary>应用器。</summary>
            private readonly Action<TTarget, CollectionChange<TItem>> _apply;

            /// <summary>诊断计数器。</summary>
            private readonly UIBindingDiagnostics _diagnostics;

            /// <summary>
            /// 构造集合订阅。
            /// </summary>
            /// <param name="target">目标。</param>
            /// <param name="list">源列表。</param>
            /// <param name="apply">应用器。</param>
            /// <param name="diagnostics">诊断计数器。</param>
            public CollectionSubscription(TTarget target, ObservableList<TItem> list,
                Action<TTarget, CollectionChange<TItem>> apply, UIBindingDiagnostics diagnostics)
            {
                _target = target;
                _list = list;
                _apply = apply;
                _diagnostics = diagnostics;
                _list.onCollectionChanged += OnChanged;
            }

            /// <summary>
            /// 退订。
            /// </summary>
            public void Dispose()
            {
                _list.onCollectionChanged -= OnChanged;
            }

            /// <summary>
            /// 增量转发。
            /// </summary>
            /// <param name="change">变更载荷。</param>
            private void OnChanged(CollectionChange<TItem> change)
            {
                if (_diagnostics != null)
                {
                    _diagnostics.CollectionChangeCount++;
                }

                _apply(_target, change);
            }
        }

        /// <summary>
        /// 空订阅：Dispose 空操作。
        /// </summary>
        private sealed class EmptySubscription : IDisposable
        {
            /// <summary>共享实例。</summary>
            public static readonly EmptySubscription Instance = new EmptySubscription();

            /// <summary>
            /// 空操作。
            /// </summary>
            public void Dispose()
            {
            }
        }
    }
}
