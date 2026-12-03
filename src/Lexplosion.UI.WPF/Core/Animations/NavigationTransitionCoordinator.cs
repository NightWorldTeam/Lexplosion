using System;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Core.Animations
{
    /// <summary>
    /// Coalesces page requests and publishes the latest destination below input
    /// and render priority. Publication never depends on animation completion.
    /// </summary>
    public sealed class NavigationTransitionCoordinator
    {
        private readonly Dispatcher _dispatcher;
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
        }

        public void Resume()
        {
            _enabled = true;
            QueuePublish();
        }

        public void Suspend()
        {
            _enabled = false;
        }

        public void ShowImmediately(object content)
        {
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
            if (!_enabled || !_hasRequest || _publishScheduled)
                return;

            _publishScheduled = true;
            _dispatcher.BeginInvoke(new Action(PublishLatest), DispatcherPriority.Background);
        }

        private void PublishLatest()
        {
            _publishScheduled = false;
            if (!_enabled || !_hasRequest)
                return;

            _hasRequest = false;
            if (ReferenceEquals(_displayedContent, _requestedContent))
                return;

            _displayedContent = _requestedContent;
            _publish(_displayedContent);
        }
    }
}
