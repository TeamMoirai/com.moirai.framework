using System;
using NUnit.Framework;
using Moirai.Atropos.UI.Binding;

namespace Moirai.Atropos.UI.Tests.EditorMode.Binding
{
    public sealed class ObservablePropertyTests
    {
        [Test]
        public void Value_相同值_不通知()
        {
            var property = new ObservableProperty<int>(1);
            int calls = 0;
            using var subscription = property.Subscribe(_ => calls++);

            property.Value = 1;

            Assert.AreEqual(0, calls);
        }

        [Test]
        public void Value_变化_通知新值()
        {
            var property = new ObservableProperty<int>(1);
            int received = 0;
            using var subscription = property.Subscribe(v => received = v);

            property.Value = 7;

            Assert.AreEqual(7, received);
            Assert.AreEqual(7, property.Value);
        }

        [Test]
        public void Dispose_订阅后不再通知()
        {
            var property = new ObservableProperty<int>(1);
            int calls = 0;
            var subscription = property.Subscribe(_ => calls++);

            subscription.Dispose();
            property.Value = 2;

            Assert.AreEqual(0, calls);
            Assert.AreEqual(0, property.SubscriberCount);
        }

        [Test]
        public void Dispose_订阅句柄_幂等()
        {
            var property = new ObservableProperty<int>(1);
            var subscription = property.Subscribe(_ => { });

            subscription.Dispose();
            subscription.Dispose();

            Assert.AreEqual(0, property.SubscriberCount);
        }

        [Test]
        public void SubscriberCount_反映订阅数()
        {
            var property = new ObservableProperty<int>(1);
            Assert.AreEqual(0, property.SubscriberCount);

            var first = property.Subscribe(_ => { });
            var second = property.Subscribe(_ => { });
            Assert.AreEqual(2, property.SubscriberCount);

            first.Dispose();
            Assert.AreEqual(1, property.SubscriberCount);

            second.Dispose();
            Assert.AreEqual(0, property.SubscriberCount);
        }

        [Test]
        public void 通知期间_订阅者自摘除_不打断其他通知()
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

        [Test]
        public void 引用类型_等值去重_按相等性()
        {
            var property = new ObservableProperty<string>("a");
            int calls = 0;
            using var subscription = property.Subscribe(_ => calls++);

            property.Value = "a";
            Assert.AreEqual(0, calls);

            property.Value = "b";
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void ViewModel_激活停用_生命周期回调各一次()
        {
            var viewModel = new ProbeViewModel();

            viewModel.Activate();
            viewModel.Activate();

            Assert.IsTrue(viewModel.IsActivated);
            Assert.AreEqual(1, viewModel.ActivatedCount);

            viewModel.Deactivate();
            viewModel.Deactivate();

            Assert.IsFalse(viewModel.IsActivated);
            Assert.AreEqual(1, viewModel.DeactivatedCount);
        }

        [Test]
        public void ViewModel_Dispose_先停用且幂等()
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
