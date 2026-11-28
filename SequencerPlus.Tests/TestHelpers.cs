using NINA.Core.Model;
using NINA.Sequencer.SequenceItem;

namespace NINA.Plugin.SequencerPlus.Tests {

    internal class CountingInstruction : SequenceItem {
        public int ExecuteCount;
        public Action<int>? OnExecute;

        public CountingInstruction() {
            Name = nameof(CountingInstruction);
        }

        private CountingInstruction(CountingInstruction cloneMe) : base(cloneMe) {
            OnExecute = cloneMe.OnExecute;
        }

        public override object Clone() => new CountingInstruction(this);

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            int n = Interlocked.Increment(ref ExecuteCount);
            OnExecute?.Invoke(n);
            return Task.CompletedTask;
        }
    }
}
