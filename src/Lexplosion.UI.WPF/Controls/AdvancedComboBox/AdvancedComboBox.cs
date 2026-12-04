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
            if (combo.Template.FindName("PART_Search", combo) is not TextBox search)
                return;

            search.Text = string.Empty;
            var scroll = combo.Template.FindName("PART_ResultsScroll", combo) as ScrollViewer;
            var empty = combo.Template.FindName("PART_NoResults", combo) as FrameworkElement;
            TextChangedEventHandler changed = (s, args) =>
            {
                UpdateSearchResults(combo, search.Text, empty);
                scroll?.ScrollToTop();
            };
            EventHandler generated = (s, args) =>
            {
                if (combo.ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated)
                    UpdateSearchResults(combo, search.Text, empty);
            };

            // ComboBoxItem normally takes keyboard focus on mouse hover.
            // Keep it in the query field while the dropdown is open.
            KeyboardFocusChangedEventHandler focus = (s, args) =>
            {
                if (args.NewFocus is ComboBoxItem && combo.IsDropDownOpen)
                    args.Handled = true;
            };
            combo.AddHandler(Keyboard.PreviewGotKeyboardFocusEvent, focus, true);
            KeyEventHandler key = (s, args) =>
            {
                if (args.Key == Key.Escape)
                {
                    combo.IsDropDownOpen = false;
                    args.Handled = true;
                }
                else if (args.Key == Key.Enter)
                {
                    for (int index = 0; index < combo.Items.Count; index++)
                    {
                        if (combo.ItemContainerGenerator.ContainerFromIndex(index) is ComboBoxItem item && item.Visibility == Visibility.Visible)
                        {
                            combo.SetCurrentValue(Selector.SelectedIndexProperty, index);
                            combo.IsDropDownOpen = false;
                            break;
                        }
                    }
                    args.Handled = true;
                }
            };
            search.PreviewKeyDown += key;

            EventHandler closed = null;
            closed = (s, args) =>
            {
                search.TextChanged -= changed;
                combo.RemoveHandler(Keyboard.PreviewGotKeyboardFocusEvent, focus);
                search.PreviewKeyDown -= key;
                combo.ItemContainerGenerator.StatusChanged -= generated;
                combo.DropDownClosed -= closed;
                UpdateSearchResults(combo, string.Empty, empty);
                search.Text = string.Empty;
            };

            search.TextChanged += changed;
            combo.ItemContainerGenerator.StatusChanged += generated;
            combo.DropDownClosed += closed;
            combo.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
            {
                if (combo.IsDropDownOpen)
                {
                    UpdateSearchResults(combo, search.Text, empty);
                    Keyboard.Focus(search);
                    scroll?.ScrollToTop();
                }
            }));
        }

        /// <summary>
        /// Filters only visual containers so typing never changes the selected item.
        /// </summary>
        private static void UpdateSearchResults(ComboBox combo, string text, FrameworkElement empty)
        {
            string query = text.Trim();
            bool hasMatches = false;

            for (int i = 0; i < combo.Items.Count; i++)
            {
                var item = combo.Items[i];
                string label = (item is ComboBoxItem option ? option.Content : item)?.ToString() ?? string.Empty;
                bool matches = label.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                hasMatches |= matches;

                if (combo.ItemContainerGenerator.ContainerFromIndex(i) is ComboBoxItem container)
                    container.SetCurrentValue(VisibilityProperty, matches ? Visibility.Visible : Visibility.Collapsed);
            }

            if (empty != null)
                empty.Visibility = hasMatches ? Visibility.Collapsed : Visibility.Visible;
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
