using System.Windows;

namespace NINA.Plugin.SequencerPlus {

    public static class CollapsibleInstructionsHelper {

        public static readonly DependencyProperty PlaceholderTextProperty = DependencyProperty.RegisterAttached(
            "PlaceholderText", typeof(string), typeof(CollapsibleInstructionsHelper),
            new FrameworkPropertyMetadata("Drop instructions here"));

        public static readonly DependencyProperty HeaderTextProperty = DependencyProperty.RegisterAttached(
            "HeaderText", typeof(string), typeof(CollapsibleInstructionsHelper),
            new FrameworkPropertyMetadata("Header Text"));

        public static string GetPlaceholderText(DependencyObject obj) => (string)obj.GetValue(PlaceholderTextProperty);
        public static void SetPlaceholderText(DependencyObject obj, string value) => obj.SetValue(PlaceholderTextProperty, value);

        public static string GetHeaderText(DependencyObject obj) => (string)obj.GetValue(HeaderTextProperty);
        public static void SetHeaderText(DependencyObject obj, string value) => obj.SetValue(HeaderTextProperty, value);
    }
}
