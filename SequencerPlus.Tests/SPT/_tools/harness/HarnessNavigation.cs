using Moq;
using NINA.Core.Utility;
using NINA.Equipment.Equipment.MyCamera;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Mediator;
using NINA.ViewModel.Sequencer;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace SPTestHarness {

    public class HarnessSequence2VM : ISequence2VM {
        public TemplateController TemplateController { get; set; }
        public IAsyncCommand StartSequenceCommand => null;
        public ICommand CancelSequenceCommand => null;
        public ISequencer Sequencer { get; set; }
        public ISequencerFactory SequencerFactory { get; set; }
        public bool IsLocked { get; set; }
        public bool CanDragAndDrop { get; set; }
        public bool IsRunning { get; set; }
        public Task Initialize() => Task.CompletedTask;
        public IList<IDeepSkyObjectContainer> GetDeepSkyObjectContainerTemplates() => new List<IDeepSkyObjectContainer>();
        public void AddTarget(IDeepSkyObjectContainer container) { }
        public void AddTargetToTargetList(IDeepSkyObjectContainer container) { }
#pragma warning disable CS0067
        public event Func<object, EventArgs, Task> SequenceStarting;
        public event Func<object, EventArgs, Task> SequenceFinished;
#pragma warning restore CS0067
        public Task SaveContainer(ISequenceContainer content, string filePath, CancellationToken token) => Task.CompletedTask;
        public string GetAdvancedSequencerSavePath() => string.Empty;
        public bool ShouldStopForChanges(string name, string hasChanges) => false;
        public void ClearHasChanged() { }
        public void UpdateDeviceInfo(CameraInfo deviceInfo) { }
        public void Dispose() { }
    }

    public static class HarnessNavigation {
        public static HarnessSequence2VM S2VM;
        public static SequenceMediator Mediator;
        public static Mock<ISequenceNavigationVM> Navigation;

        public static void Create() {
            S2VM = new HarnessSequence2VM();
            Navigation = new Mock<ISequenceNavigationVM> { DefaultValueProvider = SafeMockProvider.Instance };
            Navigation.SetupGet(x => x.Initialized).Returns(true);
            Navigation.SetupGet(x => x.Sequence2VM).Returns(S2VM);
            Mediator = new SequenceMediator();
            Mediator.RegisterSequenceNavigation(Navigation.Object);
        }
    }
}
