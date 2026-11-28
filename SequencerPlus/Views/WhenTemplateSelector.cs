using System.Windows;
using System.Windows.Controls;

namespace NINA.Plugin.SequencerPlus {

    public class WhenTemplateSelector : DataTemplateSelector {

        public DataTemplateSelector FallbackSelector { get; set; }

        public override DataTemplate SelectTemplate(object item, DependencyObject container) {
            if (container is FrameworkElement frameworkElement && item != null
                && frameworkElement.TryFindResource(new DataTemplateKey(item.GetType())) is DataTemplate result) {
                return result;
            }
            return FallbackSelector?.SelectTemplate(item, container);
        }
    }
}
