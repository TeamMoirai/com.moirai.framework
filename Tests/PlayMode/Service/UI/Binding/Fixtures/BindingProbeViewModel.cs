using Moirai.Atropos.UI.Binding;

namespace Moirai.Atropos.UI.Tests.PlayMode.Binding
{
    public sealed class BindingProbeViewModel
    {
        public readonly ObservableProperty<string> Name = new ObservableProperty<string>("hero");
        public UICommand Submit { get; }
        public int SubmitCount { get; private set; }

        public BindingProbeViewModel()
        {
            Submit = new UICommand(() => SubmitCount++);
        }
    }
}
