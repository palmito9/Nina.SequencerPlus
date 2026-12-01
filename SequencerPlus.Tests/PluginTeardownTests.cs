using Moq;
using NINA.WPF.Base.Interfaces.Mediator;
using System.Reflection;
using Settings = NINA.Plugin.SequencerPlus.Properties.Settings;

namespace NINA.Plugin.SequencerPlus.Tests {

    // PR #2 review item 10 (row 46): the plugin subscribed to the image-save mediator's BeforeFinalizeImageSaved and
    // never unsubscribed. The plugin is built as NINA builds it, through its importing constructor, with the mocking
    // factory's mock for each interface; the user settings upgrade is switched off in memory, and every static field
    // the constructor sets is restored afterwards.
    [TestFixture]
    public class PluginTeardownTests {

        private static readonly FieldInfo[] StaticFields = typeof(SequencerPlusPlugin)
            .GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(f => !f.IsLiteral && !f.IsInitOnly)
            .ToArray();

        [Test]
        public void Teardown_UnsubscribesTheImageSaveHandler() {
            var saved = StaticFields.ToDictionary(f => f, f => f.GetValue(null));
            bool updateSettings = Settings.Default.UpdateSettings;
            try {
                Settings.Default.UpdateSettings = false;
                var factory = new MockingSequencerFactory();
                var imageSave = Mock.Get(factory.Service<IImageSaveMediator>());
                var plugin = Build(factory);

                imageSave.VerifyAdd(m => m.BeforeFinalizeImageSaved += It.IsAny<Func<object, BeforeFinalizeImageSavedEventArgs, Task>>(), Times.Once());
                plugin.Teardown().GetAwaiter().GetResult();

                imageSave.VerifyRemove(m => m.BeforeFinalizeImageSaved -= It.IsAny<Func<object, BeforeFinalizeImageSavedEventArgs, Task>>(), Times.Once());
            } finally {
                Settings.Default.UpdateSettings = updateSettings;
                foreach (var field in saved) {
                    field.Key.SetValue(null, field.Value);
                }
            }
        }

        private static SequencerPlusPlugin Build(MockingSequencerFactory factory) {
            var constructor = typeof(SequencerPlusPlugin).GetConstructors()
                .Single(c => c.GetCustomAttributes(true).Any(a => a.GetType().Name == "ImportingConstructorAttribute"));
            var service = typeof(MockingSequencerFactory).GetMethod(nameof(MockingSequencerFactory.Service))!;
            var arguments = constructor.GetParameters()
                .Select(p => service.MakeGenericMethod(p.ParameterType).Invoke(factory, null))
                .ToArray();
            return (SequencerPlusPlugin)constructor.Invoke(arguments);
        }
    }
}
