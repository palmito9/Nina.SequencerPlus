using System.Windows;

namespace NINA.Plugin.SequencerPlus {

    public static class WhenBaseTemplateHelper {

        public static readonly DependencyProperty PlaceholderTextProperty = DependencyProperty.RegisterAttached(
            "PlaceholderText", typeof(string), typeof(WhenBaseTemplateHelper),
            new PropertyMetadata("Instructions"));

        public static string GetPlaceholderText(DependencyObject obj) => (string)obj.GetValue(PlaceholderTextProperty);
        public static void SetPlaceholderText(DependencyObject obj, string value) => obj.SetValue(PlaceholderTextProperty, value);
    }
}
