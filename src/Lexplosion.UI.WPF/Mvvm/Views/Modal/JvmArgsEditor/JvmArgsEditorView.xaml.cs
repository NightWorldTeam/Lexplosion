using Lexplosion.UI.WPF.Mvvm.Models.Modal;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Input;
using System.Runtime.InteropServices;
using Lexplosion.UI.WPF.Extensions;
using Lexplosion.UI.WPF.Core;
using System.ComponentModel;
using System.Windows.Media.Animation;

namespace Lexplosion.UI.WPF.Mvvm.Views.Modal
{
    public partial class JvmArgsEditorView : UserControl
    {
        private double? _wheelTarget;
        private ScrollViewer _wheelViewer;
        private DoubleAnimation _wheelAnimation;
        private JvmArgsEditorViewModel _observedViewModel;
        private bool _resetVisible;

        public JvmArgsEditorView()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is JvmArgsEditorViewModel vm)
            {
                DetachViewModel();
                _observedViewModel = vm;
                vm.PropertyChanged += OnViewModelPropertyChanged;
                UpdateResetVisibility(vm.HasChanges, false);
                vm.FocusNewEntryRequested -= OnFocusNewEntryRequested;
                vm.FocusNewEntryRequested += OnFocusNewEntryRequested;
                Focus();
            }
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (DataContext is not JvmArgsEditorViewModel vm)
                return;

            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (vm.IsConfirming)
                    vm.Confirmation.CloseCommand.Execute(null);
                else
                    vm.CloseCommand.Execute(null);
                return;
            }

            if (vm.IsConfirming)
                return;

            if (e.Key != Key.V || Keyboard.Modifiers != ModifierKeys.Control)
                return;

            if (Keyboard.FocusedElement is TextBox)
                return;

            e.Handled = true;
            PasteFromClipboard();
        }

        private void OnCopyClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is not JvmArgsEditorViewModel vm || !vm.HasEntries)
                return;

            try
            {
                Clipboard.SetText(vm.GetArguments());
                vm.NotifyCopied();
            }
            catch (ExternalException)
            {
                vm.NotifyClipboardError();
            }
        }

        private void OnPasteClick(object sender, RoutedEventArgs e)
        {
            PasteFromClipboard();
        }

        /// <summary>
        /// Reads the clipboard on the UI thread without changing the editor on failure.
        /// </summary>
        private void PasteFromClipboard()
        {
            if (DataContext is not JvmArgsEditorViewModel vm)
                return;

            try
            {
                vm.ImportArguments(Clipboard.GetText());
            }
            catch (ExternalException)
            {
                vm.NotifyClipboardError();
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            StopWheelAnimation();

            DetachViewModel();
            ResetButtonHost.BeginAnimation(WidthProperty, null);
            ResetButtonHost.BeginAnimation(OpacityProperty, null);
        }

        private void DetachViewModel()
        {
            if (_observedViewModel == null)
                return;

            _observedViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _observedViewModel.FocusNewEntryRequested -= OnFocusNewEntryRequested;
            _observedViewModel = null;
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(JvmArgsEditorViewModel.HasChanges))
                UpdateResetVisibility(_observedViewModel.HasChanges, AnimationPreferences.Enabled);
        }

        /// <summary>
        /// Changes the toolbar layout immediately when interface animations are disabled.
        /// </summary>
        private void UpdateResetVisibility(bool visible, bool animate)
        {
            if (animate && _resetVisible == visible)
                return;

            _resetVisible = visible;

            var width = visible ? 40.0 : 0.0;
            var opacity = visible ? 1.0 : 0.0;
            var currentWidth = ResetButtonHost.Width;
            var currentOpacity = ResetButtonHost.Opacity;

            ResetButtonHost.BeginAnimation(WidthProperty, null);
            ResetButtonHost.BeginAnimation(OpacityProperty, null);
            ResetButtonHost.Width = width;
            ResetButtonHost.Opacity = opacity;
            ResetButtonHost.IsHitTestVisible = visible;

            if (!animate)
                return;

            ResetButtonHost.BeginAnimation(WidthProperty, new DoubleAnimation(currentWidth, width, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });

            ResetButtonHost.BeginAnimation(OpacityProperty, new DoubleAnimation(currentOpacity, opacity, TimeSpan.FromMilliseconds(visible ? 150 : 120))
            {
                FillBehavior = FillBehavior.Stop
            });
        }

        /// <summary>
        /// Animates wheel movement in pixels while keeping list virtualization enabled.
        /// </summary>
        private void OnArgsMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var viewer = ArgsList.Template.FindName("PART_ScrollViewer", ArgsList) as ScrollViewer;

            if (viewer == null || viewer.ScrollableHeight <= 0)
                return;

            var lines = SystemParameters.WheelScrollLines;
            if (lines == 0)
                return;

            var distance = lines < 0 ? viewer.ViewportHeight : lines * 35.0;
            if (!AnimationPreferences.Enabled)
            {
                StopWheelAnimation();
                var offset = Math.Max(0, Math.Min(viewer.ScrollableHeight, viewer.VerticalOffset - e.Delta / 120.0 * distance));
                viewer.ScrollToVerticalOffset(offset);
                e.Handled = true;
                return;
            }

            var origin = _wheelTarget ?? viewer.VerticalOffset;
            var target = Math.Max(0, Math.Min(viewer.ScrollableHeight, origin - e.Delta / 120.0 * distance));

            e.Handled = true;

            if (_wheelTarget == target)
                return;

            if (_wheelAnimation != null)
                _wheelAnimation.Completed -= OnWheelAnimationCompleted;

            _wheelViewer = viewer;
            _wheelTarget = target;
            _wheelAnimation = new DoubleAnimation(viewer.VerticalOffset, target, TimeSpan.FromMilliseconds(110))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            _wheelAnimation.Completed += OnWheelAnimationCompleted;
            viewer.BeginAnimation(ScrollViewerExtensions.VerticalOffsetProperty, _wheelAnimation, HandoffBehavior.SnapshotAndReplace);
        }

        private void OnWheelAnimationCompleted(object sender, EventArgs e)
        {
            StopWheelAnimation();
        }

        /// <summary>
        /// Releases the animation clock without restoring a stale scroll offset.
        /// </summary>
        private void StopWheelAnimation()
        {
            if (_wheelAnimation != null)
                _wheelAnimation.Completed -= OnWheelAnimationCompleted;

            if (_wheelViewer != null)
            {
                var offset = _wheelViewer.VerticalOffset;
                _wheelViewer.SetValue(ScrollViewerExtensions.VerticalOffsetProperty, offset);
                _wheelViewer.BeginAnimation(ScrollViewerExtensions.VerticalOffsetProperty, null);
            }

            _wheelAnimation = null;
            _wheelViewer = null;
            _wheelTarget = null;
        }

        private void OnArgsPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            StopWheelAnimation();
        }

        private void OnFocusNewEntryRequested(JvmArgEntry entry)
        {
            if (!IsLoaded || !ArgsList.Items.Contains(entry))
                return;

            StopWheelAnimation();
            ArgsList.ScrollIntoView(entry);

            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (!IsLoaded || !ArgsList.Items.Contains(entry))
                    return;

                if (ArgsList.ItemContainerGenerator.ContainerFromItem(entry) is ListBoxItem container)
                {
                    var editor = FindKeyEditor(container);
                    editor?.Focus();
                }
            }));
        }

        private static TextBox FindKeyEditor(DependencyObject parent)
        {
            if (parent is TextBox textBox && textBox.Name == "ArgumentKey")
                return textBox;

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var editor = FindKeyEditor(VisualTreeHelper.GetChild(parent, i));

                if (editor != null)
                    return editor;
            }

            return null;
        }
    }
}
