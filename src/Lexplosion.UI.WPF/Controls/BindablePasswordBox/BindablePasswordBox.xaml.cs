using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;

namespace Lexplosion.UI.WPF.Controls
{
    /// <summary>
    /// Provides native password masking and an explicitly enabled plaintext editor.
    /// </summary>
    public partial class BindablePasswordBox : UserControl
    {
        private bool _isPasswordChanging;

        public static readonly DependencyProperty PasswordProperty =
            DependencyProperty.Register(nameof(Password), typeof(string), typeof(BindablePasswordBox),
                new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                    PasswordPropertyChanged, null, false, UpdateSourceTrigger.PropertyChanged));

        public string Password
        {
            get => (string)GetValue(PasswordProperty);
            set => SetValue(PasswordProperty, value);
        }

        public BindablePasswordBox()
        {
            InitializeComponent();
            Unloaded += (_, _) => HidePassword(false);
            IsVisibleChanged += (_, _) =>
            {
                if (!IsVisible)
                    HidePassword(false);
            };
        }

        private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (!_isPasswordChanging)
                PublishPassword(passwordBox.Password);
        }

        private void VisiblePasswordBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isPasswordChanging && revealButton?.IsChecked == true)
                PublishPassword(visiblePasswordBox.Text);
        }

        private void PublishPassword(string password)
        {
            _isPasswordChanging = true;
            try
            {
                SetCurrentValue(PasswordProperty, password);
            }
            finally
            {
                _isPasswordChanging = false;
            }
        }

        private static void PasswordPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is BindablePasswordBox control)
                control.UpdatePassword();
        }

        private void UpdatePassword()
        {
            if (_isPasswordChanging || passwordBox == null)
                return;

            _isPasswordChanging = true;
            try
            {
                if (revealButton?.IsChecked == true)
                    visiblePasswordBox.Text = Password ?? string.Empty;
                else
                    passwordBox.Password = Password ?? string.Empty;
            }
            finally
            {
                _isPasswordChanging = false;
            }
        }

        private void RevealButton_Click(object sender, RoutedEventArgs e)
        {
            if (revealButton.IsChecked != true)
            {
                HidePassword(true);
                return;
            }

            _isPasswordChanging = true;
            try
            {
                visiblePasswordBox.Text = passwordBox.Password;
                passwordBox.Clear();
                passwordBox.Visibility = Visibility.Collapsed;
                visiblePasswordBox.Visibility = Visibility.Visible;
                visiblePasswordBox.Focus();
                visiblePasswordBox.CaretIndex = visiblePasswordBox.Text.Length;
            }
            finally
            {
                _isPasswordChanging = false;
            }
        }

        /// <summary>
        /// Removes plaintext from the visible editor when masking is restored.
        /// </summary>
        private void HidePassword(bool focus)
        {
            if (visiblePasswordBox?.Visibility != Visibility.Visible)
                return;

            _isPasswordChanging = true;
            try
            {
                passwordBox.Password = visiblePasswordBox.Text;
                visiblePasswordBox.Clear();
                visiblePasswordBox.Visibility = Visibility.Collapsed;
                passwordBox.Visibility = Visibility.Visible;
                revealButton.IsChecked = false;

                if (focus)
                {
                    passwordBox.Focus();
                    if (EditingCommands.MoveToDocumentEnd.CanExecute(null, passwordBox))
                        EditingCommands.MoveToDocumentEnd.Execute(null, passwordBox);
                }
            }
            finally
            {
                _isPasswordChanging = false;
            }
        }
    }
}
