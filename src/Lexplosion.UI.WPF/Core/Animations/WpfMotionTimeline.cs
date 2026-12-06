using System;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media.Animation;

namespace Lexplosion.UI.WPF.Core.Animations
{
    /// <summary>
    /// Owns one WPF storyboard at a time. All tracks added before Begin share
    /// one timeline and one completion callback. It does not own navigation
    /// state, page loading or a ViewModel.
    /// </summary>
    public sealed class WpfMotionTimeline
    {
        private Storyboard _pending = new Storyboard();
        private Storyboard _running;
        private FrameworkElement _owner;
        private Action _completed;
        private DispatcherTimer _completionFallback;
        private EventHandler _completionHandler;

        public void Add(DependencyObject target, DependencyProperty property, DoubleAnimation animation)
        {
            if (target == null)
                throw new ArgumentNullException(nameof(target));
            if (property == null)
                throw new ArgumentNullException(nameof(property));
            if (animation == null)
                throw new ArgumentNullException(nameof(animation));

            Storyboard.SetTarget(animation, target);
            Storyboard.SetTargetProperty(animation, new PropertyPath(property));
            _pending.Children.Add(animation);
        }

        public void Begin(FrameworkElement owner, Action completed)
        {
            if (owner == null)
                throw new ArgumentNullException(nameof(owner));

            StopActive();

            var storyboard = _pending;
            _pending = new Storyboard();

            if (storyboard.Children.Count == 0)
            {
                if (completed != null)
                    completed();
                return;
            }

            _owner = owner;
            _completed = completed;
            _running = storyboard;
            _completionHandler = (sender, args) =>
            {
                if (ReferenceEquals(_running, storyboard))
                    CompleteActive();
            };
            storyboard.Completed += _completionHandler;
            storyboard.Begin(owner, true);

            // A missed clock notification must not leave the host transitioning.
            // This watchdog is cancelled on normal completion.
            if (ReferenceEquals(_running, storyboard) && _completed != null)
            {
                var duration = TimeSpan.Zero;
                foreach (Timeline track in storyboard.Children)
                {
                    if (track.Duration.HasTimeSpan && track.Duration.TimeSpan > duration)
                        duration = track.Duration.TimeSpan;
                }

                _completionFallback = new DispatcherTimer(DispatcherPriority.Background, owner.Dispatcher)
                {
                    Interval = duration + TimeSpan.FromMilliseconds(50)
                };
                _completionFallback.Tick += OnCompletionFallback;
                _completionFallback.Start();
            }
        }

        public void Cancel()
        {
            StopActive();
            _pending.Children.Clear();
        }

        private void OnCompletionFallback(object sender, EventArgs e)
        {
            if (ReferenceEquals(sender, _completionFallback))
                CompleteActive();
        }

        private void CompleteActive()
        {
            if (_running == null || _completed == null)
                return;

            var completed = _completed;
            _completed = null;
            UnsubscribeCompletion();

            // Removing the clock here would restore the old positions before
            // a deferred completion handler can settle the presenters.
            completed();
        }

        private void UnsubscribeCompletion()
        {
            if (_completionFallback != null)
            {
                _completionFallback.Stop();
                _completionFallback.Tick -= OnCompletionFallback;
                _completionFallback = null;
            }

            if (_running != null && _completionHandler != null)
                _running.Completed -= _completionHandler;

            _completionHandler = null;
        }

        private void StopActive()
        {
            UnsubscribeCompletion();

            var running = _running;
            var owner = _owner;

            _running = null;
            _owner = null;
            _completed = null;

            if (running == null)
                return;

            if (owner != null)
                running.Remove(owner);
        }
    }
}
