using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace NINA.Plugin.SequencerPlus {

    public class WhenTreeViewDepthToColorConverter : IMultiValueConverter {

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) {
            if (values == null || values.Length < 2) return Brushes.Transparent;

            Color baseColor = Color.FromRgb(91, 143, 191);
            if (values[0] is SolidColorBrush solidColorBrush) {
                baseColor = solidColorBrush.Color;
            }

            int depth = 0;
            if (values[1] is DependencyObject dependencyObject) {
                depth = GetDepth(dependencyObject);
            }
            if (values.Length > 2) {
                depth += GetDepthOffset(values[2]);
            }

            var result = new SolidColorBrush(GetDepthColor(baseColor, depth));
            result.Freeze();
            return result;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) {
            throw new NotImplementedException();
        }

        private static int GetDepth(DependencyObject dependencyObject) {
            return GetTreeViewDepth(dependencyObject) + GetNestedPowerupsDepth(dependencyObject);
        }

        private static int GetDepthOffset(object value) {
            if (value is int i) return i;
            if (value is double d) return (int)d;
            if (value is float f) return (int)f;
            if (value is string s && int.TryParse(s, out var r)) return r;
            return 0;
        }

        private static int GetTreeViewDepth(DependencyObject dependencyObject) {
            int count = 0;
            for (DependencyObject d = dependencyObject; d != null; d = GetParent(d)) {
                if (d is TreeViewItem) count++;
            }
            return Math.Max(0, count - 1);
        }

        private static int GetNestedPowerupsDepth(DependencyObject dependencyObject) {
            int count = 0;
            for (DependencyObject d = dependencyObject; d != null; d = GetParent(d)) {
                if (d is PowerupsContainerView) count++;
            }
            return count <= 0 ? 0 : count;
        }

        private static DependencyObject GetParent(DependencyObject dependencyObject) {
            if (dependencyObject == null) return null;
            if (dependencyObject is FrameworkElement { Parent: not null } fe) return fe.Parent;
            return VisualTreeHelper.GetParent(dependencyObject);
        }

        private static Color GetDepthColor(Color baseColor, int depth) {
            RgbToHsl(baseColor, out var h, out var _, out var _);
            bool isLight = RelativeLuminance(baseColor) < 0.45;
            double h2 = (h + 180.0 + (double)depth * 137.50776405003785) % 360.0;
            double s2 = Clamp(0.5 + (double)(depth % 2) * 0.08, 0.45, 0.65);
            double l2 = isLight ? 0.58 : 0.28;
            double minLight = isLight ? 0.5 : 0.18;
            double maxLight = isLight ? 0.68 : 0.38;
            return AdjustForContrast(HslToRgb(h2, s2, l2), baseColor, 3.0, isLight, minLight, maxLight);
        }

        private static Color AdjustForContrast(Color candidate, Color reference, double minContrastRatio, bool goLighter, double minLight, double maxLight) {
            RgbToHsl(candidate, out var h, out var s, out var l);
            for (int i = 0; i < 30; i++) {
                if (ContrastRatio(candidate, reference) >= minContrastRatio) return candidate;
                l += goLighter ? 0.025 : -0.025;
                l = Clamp(l, minLight, maxLight);
                candidate = HslToRgb(h, s, l);
            }
            return candidate;
        }

        private static double ContrastRatio(Color a, Color b) {
            double la = RelativeLuminance(a), lb = RelativeLuminance(b);
            if (la < lb) { double tmp = lb; lb = la; la = tmp; }
            return (la + 0.05) / (lb + 0.05);
        }

        private static double RelativeLuminance(Color color) {
            return 0.2126 * SrgbToLinear(color.R / 255.0)
                 + 0.7152 * SrgbToLinear(color.G / 255.0)
                 + 0.0722 * SrgbToLinear(color.B / 255.0);
        }

        private static double SrgbToLinear(double value) {
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        private static void RgbToHsl(Color color, out double h, out double s, out double l) {
            double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double delta = max - min;
            l = (max + min) / 2.0;
            if (Math.Abs(delta) < double.Epsilon) { h = 0; s = 0; return; }
            s = l > 0.5 ? delta / (2.0 - max - min) : delta / (max + min);
            if (Math.Abs(max - r) < double.Epsilon) h = 60.0 * ((g - b) / delta % 6.0);
            else if (Math.Abs(max - g) < double.Epsilon) h = 60.0 * ((b - r) / delta + 2.0);
            else h = 60.0 * ((r - g) / delta + 4.0);
            if (h < 0) h += 360.0;
        }

        private static Color HslToRgb(double h, double s, double l) {
            h = (h % 360.0 + 360.0) % 360.0;
            s = Clamp(s, 0.0, 1.0);
            l = Clamp(l, 0.0, 1.0);
            double c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
            double x = c * (1.0 - Math.Abs(h / 60.0 % 2.0 - 1.0));
            double m = l - c / 2.0;
            double r, g, b;
            if (h < 60) { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return Color.FromRgb(
                (byte)Math.Round((r + m) * 255.0),
                (byte)Math.Round((g + m) * 255.0),
                (byte)Math.Round((b + m) * 255.0));
        }

        private static double Clamp(double value, double min, double max) {
            return value < min ? min : value > max ? max : value;
        }
    }
}
