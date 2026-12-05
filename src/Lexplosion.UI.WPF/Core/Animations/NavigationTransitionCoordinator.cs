using System;
using System.Windows.Threading;
using System.Windows.Media;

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
        private bool _waitingForRender;
        private TimeSpan? _firstRenderTime;
        private DispatcherTimer _renderFallback;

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
            CancelRenderWait();
        }

        public void ShowImmediately(object content)
        {
            CancelRenderWait();
            _hasRequest = false;
            _requestedContent = content;
            _displayedContent = content;
            _publish(content);
        }

        /// <summary>
        /// Optionally allows the input indicator to advance one rendered frame before
        /// expensive page activation. A later request replaces the waiting destination.
        /// </summary>
        public void Request(object content, bool waitForRender = false)
        {
            CancelRenderWait();
            _requestedContent = content;
            _hasRequest = true;

            if (_enabled && waitForRender && !ReferenceEquals(_displayedContent, content))
            {
                _waitingForRender = true;
                CompositionTarget.Rendering += OnRendering;

                // Rendering can be suspended when the window is occluded or minimized.
                // Do not let a missing frame block navigation indefinitely.
                _renderFallback = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(80)
                };
                _renderFallback.Tick += OnRenderFallback;
                _renderFallback.Start();
            }

            QueuePublish();
        }

        private void OnRendering(object sender, EventArgs e)
        {
            if (!(e is RenderingEventArgs frame))
                return;

            // The first frame may only establish the animation's initial clock value.
            // Allow the next distinct frame to advance the caret before activation.
            if (!_firstRenderTime.HasValue)
            {
                _firstRenderTime = frame.RenderingTime;
                return;
            }

            if (_firstRenderTime.Value != frame.RenderingTime)
                CompleteRenderWait();
        }

        private void OnRenderFallback(object sender, EventArgs e)
        {
            CompleteRenderWait();
        }

        private void CompleteRenderWait()
        {
            CancelRenderWait();
            QueuePublish();
        }

        private void CancelRenderWait()
        {
            if (_waitingForRender)
            {
                CompositionTarget.Rendering -= OnRendering;
                _waitingForRender = false;
            }

            _firstRenderTime = null;
            if (_renderFallback != null)
            {
                _renderFallback.Stop();
                _renderFallback.Tick -= OnRenderFallback;
                _renderFallback = null;
            }
        }

        private void QueuePublish()
        {
            if (!_enabled || !_hasRequest || _publishScheduled || _waitingForRender)
                return;

            _publishScheduled = true;
            _dispatcher.BeginInvoke(new Action(PublishLatest), DispatcherPriority.Background);
        }

        private void PublishLatest()
        {
            _publishScheduled = false;
            if (!_enabled || !_hasRequest || _waitingForRender)
                return;

            _hasRequest = false;
            if (ReferenceEquals(_displayedContent, _requestedContent))
                return;

            _displayedContent = _requestedContent;
            _publish(_displayedContent);
        }
    }
}
