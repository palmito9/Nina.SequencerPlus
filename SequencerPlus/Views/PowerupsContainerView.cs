using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using NINA.Core.Enum;
using NINA.Core.Utility;

namespace NINA.Plugin.SequencerPlus {

    public partial class PowerupsContainerView : UserControl {

        public static readonly DependencyProperty ShowSaveAsTemplateButtonProperty =
            DependencyProperty.Register("ShowSaveAsTemplateButton", typeof(bool), typeof(PowerupsContainerView), new PropertyMetadata(true));

        public static readonly DependencyProperty UseFunctionSaveButtonProperty =
            DependencyProperty.Register("UseFunctionSaveButton", typeof(bool), typeof(PowerupsContainerView), new PropertyMetadata(false));

        public static readonly DependencyProperty SequenceContainerContentProperty =
            DependencyProperty.Register("SequenceContainerContent", typeof(object), typeof(PowerupsContainerView));

        public static readonly DependencyProperty ShowDetailsProperty =
            DependencyProperty.Register("ShowDetails", typeof(bool), typeof(PowerupsContainerView), new PropertyMetadata(true));

        public static readonly DependencyProperty HeaderAddonProperty =
            DependencyProperty.Register("HeaderAddon", typeof(object), typeof(PowerupsContainerView), new PropertyMetadata(null));

        public static readonly DependencyProperty AllowTriggersProperty =
            DependencyProperty.Register("AllowTriggers", typeof(object), typeof(PowerupsContainerView), new PropertyMetadata(true));

        public static readonly DependencyProperty AllowConditionsProperty =
            DependencyProperty.Register("AllowConditions", typeof(object), typeof(PowerupsContainerView), new PropertyMetadata(true));

        public static readonly DependencyProperty AllowInstructionsProperty =
            DependencyProperty.Register("AllowInstructions", typeof(object), typeof(PowerupsContainerView), new PropertyMetadata(true));

        public static readonly DependencyProperty HeaderAddonTemplateProperty =
            DependencyProperty.Register("HeaderAddonTemplate", typeof(DataTemplate), typeof(PowerupsContainerView), new PropertyMetadata(null));

        public static readonly DependencyProperty SuppressInternalItemsRenderingProperty =
            DependencyProperty.Register("SuppressInternalItemsRendering", typeof(bool), typeof(PowerupsContainerView), new PropertyMetadata(false));

        public bool ShowSaveAsTemplateButton {
            get => (bool)GetValue(ShowSaveAsTemplateButtonProperty);
            set => SetValue(ShowSaveAsTemplateButtonProperty, value);
        }

        public bool UseFunctionSaveButton {
            get => (bool)GetValue(UseFunctionSaveButtonProperty);
            set => SetValue(UseFunctionSaveButtonProperty, value);
        }

        public object SequenceContainerContent {
            get => GetValue(SequenceContainerContentProperty);
            set => SetValue(SequenceContainerContentProperty, value);
        }

        public bool ShowDetails {
            get => (bool)GetValue(ShowDetailsProperty);
            set => SetValue(ShowDetailsProperty, value);
        }

        public object HeaderAddon {
            get => GetValue(HeaderAddonProperty);
            set => SetValue(HeaderAddonProperty, value);
        }

        public bool AllowTriggers {
            get => (bool)GetValue(AllowTriggersProperty);
            set => SetValue(AllowTriggersProperty, value);
        }

        public bool AllowConditions {
            get => (bool)GetValue(AllowConditionsProperty);
            set => SetValue(AllowConditionsProperty, value);
        }

        public bool AllowInstructions {
            get => (bool)GetValue(AllowInstructionsProperty);
            set => SetValue(AllowInstructionsProperty, value);
        }

        public DataTemplate HeaderAddonTemplate {
            get => (DataTemplate)GetValue(HeaderAddonTemplateProperty);
            set => SetValue(HeaderAddonTemplateProperty, value);
        }

        public bool SuppressInternalItemsRendering {
            get => (bool)GetValue(SuppressInternalItemsRenderingProperty);
            set => SetValue(SuppressInternalItemsRenderingProperty, value);
        }

        public PowerupsContainerView() {
            InitializeComponent();
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters) {
            return new PointHitTestResult(this, hitTestParameters.HitPoint);
        }

        private void MenuItemTarget_Click(object sender, RoutedEventArgs e) {
            if (!(sender is Control { DataContext: var dataContext })) return;
            var target = dataContext as TargetSequenceContainer;
            if (target != null) {
                if (DataContext is SequenceContainer container) {
                    var p = new DropIntoParameters((IDroppable)(object)target);
                    p.Position = DropTargetEnum.Center;
                    container.DropIntoCommand.Execute(p);
                }
            }
        }

        private void MenuItemTemplate_Click(object sender, RoutedEventArgs e) {
            if (!(sender is Control { DataContext: var dataContext })) return;
            var template = dataContext as TemplatedSequenceContainer;
            if (template != null) {
                if (DataContext is SequenceContainer container) {
                    var p = new DropIntoParameters((IDroppable)(object)template);
                    p.Position = DropTargetEnum.Center;
                    container.DropIntoCommand.Execute(p);
                }
            }
        }

        private void MenuItemInstruction_Click(object sender, RoutedEventArgs e) {
            if (!(sender is Control { DataContext: var dataContext })) return;
            var sidebar = dataContext as SidebarEntity;
            if (sidebar == null) return;
            var item = sidebar.Entity as ISequenceItem;
            if (item != null && DataContext is SequenceContainer container) {
                var p = new DropIntoParameters((IDroppable)(object)item);
                p.Position = DropTargetEnum.Center;
                container.DropIntoCommand.Execute(p);
            }
        }

        private void MenuItemTrigger_Click(object sender, RoutedEventArgs e) {
            if (!(sender is Control { DataContext: var dataContext })) return;
            var sidebar = dataContext as SidebarEntity;
            if (sidebar == null) return;
            var trigger = sidebar.Entity as ISequenceTrigger;
            if (trigger != null && DataContext is SequenceContainer container) {
                var p = new DropIntoParameters((IDroppable)(object)trigger);
                p.Position = DropTargetEnum.Center;
                container.DropIntoTriggersCommand.Execute(p);
            }
        }

        private void MenuItemCondition_Click(object sender, RoutedEventArgs e) {
            if (!(sender is Control { DataContext: var dataContext })) return;
            var sidebar = dataContext as SidebarEntity;
            if (sidebar == null) return;
            var condition = sidebar.Entity as NINA.Sequencer.Conditions.ISequenceCondition;
            if (condition != null && DataContext is SequenceContainer container) {
                var p = new DropIntoParameters((IDroppable)(object)condition);
                p.Position = DropTargetEnum.Center;
                container.DropIntoConditionsCommand.Execute(p);
            }
        }

        private void TemplateContainerButton_Click(object sender, RoutedEventArgs e) {
            if (!(sender is Control { DataContext: var dataContext })) return;
            var seqContainer = dataContext as ISequenceContainer;
            if (seqContainer != null) {
                var fe = Content as FrameworkElement;
                var vm = fe?.Resources?["ViewModel"];
                if (vm is BindingProxy bp) vm = bp.Data;
                if (vm != null) {
                    var cmd = vm.GetType().GetProperty("AddTemplateCommand")?.GetValue(vm) as ICommand;
                    if (cmd != null) {
                        var p = new DropIntoParameters((IDroppable)(object)seqContainer);
                        p.Position = DropTargetEnum.Center;
                        cmd.Execute(p);
                    }
                }
            }
        }

        private void SaveAsFunctionTemplateButton_Click(object sender, RoutedEventArgs e) {
            if (!(sender is Control ctrl)) return;
            var dataContext = ctrl.DataContext;
            var fe = Content as FrameworkElement;
            var vm = fe?.Resources?["ViewModel"];
            if (vm is BindingProxy bp) vm = bp.Data;
            if (vm != null) {
                var tc = vm.GetType().GetProperty("TemplateController")?.GetValue(vm);
                if (tc != null) {
                    dataContext.GetType().GetMethod("SaveAsFunctionTemplate")?.Invoke(dataContext, new object[] { tc });
                }
            }
        }

        private void TargetContainerButton_Click(object sender, RoutedEventArgs e) {
            if (!(sender is Control { DataContext: var dataContext })) return;
            var dsoContainer = dataContext as NINA.Sequencer.Container.IDeepSkyObjectContainer;
            if (dsoContainer != null) {
                var fe = Content as FrameworkElement;
                var vm = fe?.Resources?["ViewModel"];
                if (vm is BindingProxy bp) vm = bp.Data;
                if (vm != null) {
                    var cmd = vm.GetType().GetProperty("AddTargetToControllerCommand")?.GetValue(vm) as ICommand;
                    if (cmd != null) {
                        var p = new DropIntoParameters((IDroppable)(object)dsoContainer);
                        p.Position = DropTargetEnum.Center;
                        cmd.Execute(p);
                    }
                }
            }
        }

        protected override void OnVisualParentChanged(DependencyObject oldParent) {
            base.OnVisualParentChanged(oldParent);
            if (ReadLocalValue(SuppressInternalItemsRenderingProperty) == DependencyProperty.UnsetValue) {
                TreeViewItem treeViewItem = FindVisualParent<TreeViewItem>();
                if (treeViewItem != null && DataContext != null) {
                    SuppressInternalItemsRendering = treeViewItem.DataContext == DataContext;
                } else {
                    SuppressInternalItemsRendering = false;
                }
            }
        }

        private T FindVisualParent<T>() where T : DependencyObject {
            for (DependencyObject parent = VisualTreeHelper.GetParent(this); parent != null; parent = VisualTreeHelper.GetParent(parent)) {
                if (parent is T result) return result;
            }
            return null;
        }
    }
}
