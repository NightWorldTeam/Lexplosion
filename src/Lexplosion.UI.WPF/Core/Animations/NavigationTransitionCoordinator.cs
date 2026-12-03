using System;
using System.Windows;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Core.Animations
{
    /// <summary>
    /// Coalesces page requests and publishes the latest destination below input
    /// and render priority. Publication never depends on animation completion.
    /// </summary>
    public sealed class NavigationTransitionCoordinator
    {
        public static readonly DependencyProperty CurrentProperty =
            DependencyProperty.RegisterAttached("Current", typeof(NavigationTransitionCoordinator),
                typeof(NavigationTransitionCoordinator),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

        private readonly Dispatcher _dispatcher;
        private readonly DispatcherTimer _publicationDelay;
        private DispatcherOperation _delayStart;
        private readonly Action<object> _publish;
        private object _displayedContent;
        private object _requestedContent;
        private bool _hasRequest;
        private bool _enabled;
        private bool _publishScheduled;

        public NavigationTransitionCoordinator(Dispatcher dispatcher, Action<object> publish)
        {
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            _publish = publish ?? throw new ArgumentNullException(nameof(publish));
            _publicationDelay = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
            _publicationDelay.Tick += OnPublicationDelayElapsed;
        }

        public static NavigationTransitionCoordinator GetCurrent(DependencyObject element)
        {
            return (NavigationTransitionCoordinator)element.GetValue(CurrentProperty);
        }

        public static void SetCurrent(DependencyObject element, NavigationTransitionCoordinator value)
        {
            element.SetValue(CurrentProperty, value);
        }

        /// <summary>
        /// Gives selection motion time to render before materializing a heavy page.
        /// The latest destination is published even when no animation completes.
        /// </summary>
        public void DeferPublication(TimeSpan duration)
        {
            CancelPublicationDelay();
            if (_enabled && duration > TimeSpan.Zero)
            {
                // Let the dispatcher process pending rendering before timing
                // the visual deferral. Navigation does not await a motion event.
                _delayStart = _dispatcher.BeginInvoke(new Action(() =>
                {
                    _delayStart = null;
                    _publicationDelay.Interval = duration;
                    _publicationDelay.Start();
                }), DispatcherPriority.Loaded);
            }

            QueuePublish();
        }

        private bool IsPublicationDeferred => _delayStart != null || _publicationDelay.IsEnabled;

        private void CancelPublicationDelay()
        {
            _delayStart?.Abort();
            _delayStart = null;
            _publicationDelay.Stop();
        }

        private void OnPublicationDelayElapsed(object sender, EventArgs e)
        {
            _publicationDelay.Stop();
            QueuePublish();
        }

        public void Resume()
        {
            _enabled = true;
            QueuePublish();
        }

        public void Suspend()
        {
            _enabled = false;
            CancelPublicationDelay();
        }

        public void ShowImmediately(object content)
        {
            CancelPublicationDelay();
            _hasRequest = false;
            _requestedContent = content;
            _displayedContent = content;
            _publish(content);
        }

        public void Request(object content)
        {
            _requestedContent = content;
            _hasRequest = true;
            QueuePublish();
        }

        private void QueuePublish()
        {
            if (!_enabled || !_hasRequest || _publishScheduled || IsPublicationDeferred)
                return;

            _publishScheduled = true;
            _dispatcher.BeginInvoke(new Action(PublishLatest), DispatcherPriority.Background);
        }

        private void PublishLatest()
        {
            _publishScheduled = false;
            if (!_enabled || !_hasRequest || IsPublicationDeferred)
                return;

            _hasRequest = false;
            if (ReferenceEquals(_displayedContent, _requestedContent))
                return;

            _displayedContent = _requestedContent;
            _publish(_displayedContent);
        }
    }
}
