using System;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    public sealed class ObservablePropertyTests
    {
        /// <summary>
        /// 原名：Value_相同值_不通知
        /// </summary>
        [Test]
        public void Value_SameValue_DoesNotNotify()
        {
            var property = new ObservableProperty<int>(1);
            int calls = 0;
            using var subscription = property.Subscribe(_ => calls++);

            property.Value = 1;

            Assert.AreEqual(0, calls);
        }

        /// <summary>
        /// 原名：Value_变化_通知新值
        /// </summary>
        [Test]
        public void Value_Changed_NotifiesNewValue()
        {
            var property = new ObservableProperty<int>(1);
            int received = 0;
            using var subscription = property.Subscribe(v => received = v);

            property.Value = 7;

            Assert.AreEqual(7, received);
            Assert.AreEqual(7, property.Value);
        }

        /// <summary>
        /// 原名：Dispose_订阅后不再通知
        /// </summary>
        [Test]
        public void Dispose_AfterSubscribe_NoLongerNotifies()
        {
            var property = new ObservableProperty<int>(1);
            int calls = 0;
            var subscription = property.Subscribe(_ => calls++);

            subscription.Dispose();
            property.Value = 2;

            Assert.AreEqual(0, calls);
            Assert.AreEqual(0, property.SubscriberCount);
        }

        /// <summary>
        /// 原名：通知期间_订阅者自摘除_不打断其他通知
        /// </summary>
        [Test]
        public void SelfUnsubscribeDuringNotification_DoesNotInterruptOthers()
        {
            var property = new ObservableProperty<int>(1);
            int selfCalls = 0;
            int otherCalls = 0;
            IDisposable self = null;
            self = property.Subscribe(_ =>
            {
                selfCalls++;
                self.Dispose();
            });
            using var other = property.Subscribe(_ => otherCalls++);

            property.Value = 2;
            property.Value = 3;

            Assert.AreEqual(1, selfCalls, "自摘除后不应再收到通知。");
            Assert.AreEqual(2, otherCalls);
        }

        /// <summary>
        /// 原名：ViewModel_Dispose_先停用且幂等
        /// </summary>
        [Test]
        public void ViewModel_Dispose_DeactivatesOnceAndIsIdempotent()
        {
            var viewModel = new ProbeViewModel();
            viewModel.Activate();

            viewModel.Dispose();
            viewModel.Dispose();

            Assert.IsTrue(viewModel.IsDisposed);
            Assert.AreEqual(1, viewModel.DeactivatedCount, "Dispose 应先停用一次。");
            Assert.AreEqual(1, viewModel.DisposedCount, "Dispose 钩子只执行一次。");
            Assert.IsFalse(viewModel.IsActivated);
        }

        /// <summary>
        /// 探针 ViewModel：记录生命周期回调次数。
        /// </summary>
        private sealed class ProbeViewModel : ViewModelBase
        {
            public int ActivatedCount { get; private set; }

            public int DeactivatedCount { get; private set; }

            public int DisposedCount { get; private set; }

            protected override void OnActivated()
            {
                ActivatedCount++;
            }

            protected override void OnDeactivated()
            {
                DeactivatedCount++;
            }

            protected override void OnDisposed()
            {
                DisposedCount++;
            }
        }
    }
}
