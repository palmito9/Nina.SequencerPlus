using System.Windows;
using System.Windows.Controls;

namespace NINA.Plugin.SequencerPlus {

    public partial class InstructionsContainerView : UserControl {

        public static readonly DependencyProperty HeaderContentProperty =
            DependencyProperty.Register("HeaderContent", typeof(object), typeof(InstructionsContainerView));

        public static readonly DependencyProperty ShowItemsProperty =
            DependencyProperty.Register("ShowItems", typeof(bool), typeof(InstructionsContainerView), new PropertyMetadata(true));

        public static readonly DependencyProperty ShowConditionsProperty =
            DependencyProperty.Register("ShowConditions", typeof(bool), typeof(InstructionsContainerView), new PropertyMetadata(true));

        public static readonly DependencyProperty ShowTriggersProperty =
            DependencyProperty.Register("ShowTriggers", typeof(bool), typeof(InstructionsContainerView), new PropertyMetadata(true));

        public static readonly DependencyProperty ItemsHeaderProperty =
            DependencyProperty.Register("ItemsHeader", typeof(object), typeof(InstructionsContainerView), new PropertyMetadata("Instructions"));

        public static readonly DependencyProperty ConditionsHeaderProperty =
            DependencyProperty.Register("ConditionsHeader", typeof(object), typeof(InstructionsContainerView), new PropertyMetadata("Conditions"));

        public static readonly DependencyProperty TriggersHeaderProperty =
            DependencyProperty.Register("TriggersHeader", typeof(object), typeof(InstructionsContainerView), new PropertyMetadata("Triggers"));

        public object HeaderContent {
            get => GetValue(HeaderContentProperty);
            set => SetValue(HeaderContentProperty, value);
        }

        public bool ShowItems {
            get => (bool)GetValue(ShowItemsProperty);
            set => SetValue(ShowItemsProperty, value);
        }

        public bool ShowConditions {
            get => (bool)GetValue(ShowConditionsProperty);
            set => SetValue(ShowConditionsProperty, value);
        }

        public bool ShowTriggers {
            get => (bool)GetValue(ShowTriggersProperty);
            set => SetValue(ShowTriggersProperty, value);
        }

        public object ItemsHeader {
            get => GetValue(ItemsHeaderProperty);
            set => SetValue(ItemsHeaderProperty, value);
        }

        public object ConditionsHeader {
            get => GetValue(ConditionsHeaderProperty);
            set => SetValue(ConditionsHeaderProperty, value);
        }

        public object TriggersHeader {
            get => GetValue(TriggersHeaderProperty);
            set => SetValue(TriggersHeaderProperty, value);
        }

        public InstructionsContainerView() {
            InitializeComponent();
        }
    }
}
