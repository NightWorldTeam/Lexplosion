using System.Windows;
using System.Windows.Controls;
using System;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Input;

namespace Lexplosion.UI.WPF.Controls
{
    public class AdvancedComboBox : ComboBox
    {
        public static readonly DependencyProperty IsSearchEnabledProperty = DependencyProperty.RegisterAttached(
            "IsSearchEnabled", typeof(bool), typeof(AdvancedComboBox), new PropertyMetadata(false, OnSearchEnabledChanged));

        public static bool GetIsSearchEnabled(DependencyObject element) => (bool)element.GetValue(IsSearchEnabledProperty);

        public static void SetIsSearchEnabled(DependencyObject element, bool value)
        {
            element.SetValue(IsSearchEnabledProperty, value);
        }

        private static void OnSearchEnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is not ComboBox combo)
                return;

            if ((bool)e.NewValue)
                combo.DropDownOpened += OnSearchOpened;
            else
                combo.DropDownOpened -= OnSearchOpened;
        }

        private static void OnSearchOpened(object sender, EventArgs e)
        {
            var combo = (ComboBox)sender;
            if (combo.Template.FindName("PART_Search", combo) is not SearchBox search)
                return;

            search.Text = string.Empty;
            TextChangedEventHandler changed = (s, args) => FilterItems(combo, search.Text);
            EventHandler generated = (s, args) =>
            {
                if (combo.ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated)
                    FilterItems(combo, search.Text);
            };

            MouseButtonEventHandler mouse = (s, args) => args.Handled = true;
            search.AddHandler(UIElement.MouseDownEvent, mouse);
            search.AddHandler(UIElement.MouseUpEvent, mouse);

            EventHandler closed = null;
            closed = (s, args) =>
            {
                search.TextChanged -= changed;
                search.RemoveHandler(UIElement.MouseDownEvent, mouse);
                search.RemoveHandler(UIElement.MouseUpEvent, mouse);
                combo.ItemContainerGenerator.StatusChanged -= generated;
                combo.DropDownClosed -= closed;
                FilterItems(combo, string.Empty);
                search.Text = string.Empty;
            };

            search.TextChanged += changed;
            combo.ItemContainerGenerator.StatusChanged += generated;
            combo.DropDownClosed += closed;
            combo.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                if (combo.IsDropDownOpen)
                    Keyboard.Focus(search);
            }));
        }

        /// <summary>
        /// Filters only visual containers so typing never changes the selected item.
        /// </summary>
        private static void FilterItems(ComboBox combo, string text)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (combo.ItemContainerGenerator.ContainerFromIndex(i) is not ComboBoxItem container)
                    continue;

                bool matches = string.IsNullOrWhiteSpace(text) ||
                    (combo.Items[i]?.ToString() ?? string.Empty).IndexOf(text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
                container.SetCurrentValue(VisibilityProperty, matches ? Visibility.Visible : Visibility.Collapsed);
            }
        }

        public static readonly DependencyProperty IsLoadingProperty
            = DependencyProperty.Register(nameof(IsLoading), typeof(bool), typeof(AdvancedComboBox),
            new FrameworkPropertyMetadata());


        public bool IsLoading
        {
            get => (bool)GetValue(IsLoadingProperty);
            set => SetValue(IsLoadingProperty, value);
        }


        #region Constructors


        static AdvancedComboBox()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(AdvancedComboBox), new FrameworkPropertyMetadata(typeof(AdvancedComboBox)));
        }

        public AdvancedComboBox()
        {
        }


        #endregion Constructors
    }
}
