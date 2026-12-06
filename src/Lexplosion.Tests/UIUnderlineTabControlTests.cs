using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Shapes;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Controls;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public sealed class UIUnderlineTabControlTests
    {
        [Test]
        public void SelectionPublishesContentBeforeControlIsLoaded()
        {
            var tabs = new UIUnderlineTabControl();
            var firstContent = new object();
            var secondContent = new object();

            tabs.Items.Add(new TabItem { Content = firstContent });
            tabs.Items.Add(new TabItem { Content = secondContent });

            tabs.SelectedIndex = 0;
            Assert.That(tabs.DisplayedContent, Is.SameAs(firstContent));

            tabs.SelectedIndex = 1;
            Assert.That(tabs.DisplayedContent, Is.SameAs(secondContent));

            tabs.SelectedIndex = 0;
            Assert.That(tabs.DisplayedContent, Is.SameAs(firstContent));
        }

        [Test]
        public void KeepContentAliveRetainsVisitedPresenters()
        {
            var host = new FrameworkElementFactory(typeof(Grid), "PART_CachedContent");
            var tabs = new UIUnderlineTabControl
            {
                KeepContentAlive = true,
                Template = new ControlTemplate(typeof(UIUnderlineTabControl)) { VisualTree = host }
            };

            var first = new object();
            var second = new object();
            tabs.Items.Add(new TabItem { Content = first });
            tabs.Items.Add(new TabItem { Content = second });
            tabs.ApplyTemplate();

            tabs.SelectedIndex = 0;
            var grid = (Grid)tabs.Template.FindName("PART_CachedContent", tabs);
            var firstPresenter = (ContentPresenter)grid.Children[0];

            tabs.SelectedIndex = 1;
            Assert.That(grid.Children.Count, Is.EqualTo(2));
            Assert.That(firstPresenter.Visibility, Is.EqualTo(Visibility.Collapsed));

            tabs.SelectedIndex = 0;
            Assert.That(grid.Children[0], Is.SameAs(firstPresenter));
            Assert.That(firstPresenter.Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(firstPresenter.Content, Is.SameAs(first));
        }

        [TestCase(ContentControlAnimation.SlideToLeft)]
        [TestCase(ContentControlAnimation.LiveSlideToLeft)]
        public void RapidSelectionPublishesLatestTab(ContentControlAnimation animation)
        {
            if (!AnimationPreferences.Enabled)
                Assert.Ignore("Animations are disabled by the current environment.");

            var first = new object();
            var second = new object();
            var third = new object();

            var presenterGrid = new FrameworkElementFactory(typeof(Grid));
            presenterGrid.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter), "PART_FirstContent"));
            var secondPresenter = new FrameworkElementFactory(typeof(ContentPresenter), "PART_SecondContent");
            secondPresenter.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            presenterGrid.AppendChild(secondPresenter);
            var snapshot = new FrameworkElementFactory(typeof(Rectangle), "PART_PaintArea");
            snapshot.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            presenterGrid.AppendChild(snapshot);

            var animatedHost = new FrameworkElementFactory(typeof(AnimatedContentControl), "PART_AnimatedContent");
            animatedHost.SetValue(Control.TemplateProperty, new ControlTemplate(typeof(AnimatedContentControl)) { VisualTree = presenterGrid });
            animatedHost.SetBinding(AnimatedContentControl.AnimationTypeProperty, new Binding(nameof(UIUnderlineTabControl.EffectiveContentAnimation))
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            animatedHost.SetValue(AnimatedContentControl.TransitionDurationProperty, new Duration(TimeSpan.FromMilliseconds(550)));
            animatedHost.SetBinding(ContentControl.ContentProperty, new Binding(nameof(UIUnderlineTabControl.DisplayedContent))
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });

            var tabs = new UIUnderlineTabControl
            {
                ContentAnimation = animation,
                Template = new ControlTemplate(typeof(UIUnderlineTabControl)) { VisualTree = animatedHost }
            };

            tabs.Items.Add(new TabItem { Content = first });
            tabs.Items.Add(new TabItem { Content = second });
            tabs.Items.Add(new TabItem { Content = third });
            tabs.SelectedIndex = 0;

            var window = new Window { Content = tabs, Width = 320, Height = 200, ShowActivated = false, ShowInTaskbar = false };
            var published = new List<object>();
            var descriptor = DependencyPropertyDescriptor.FromProperty(UIUnderlineTabControl.DisplayedContentProperty, typeof(UIUnderlineTabControl));
            EventHandler record = (sender, args) => published.Add(tabs.DisplayedContent);

            try
            {
                window.Show();
                window.UpdateLayout();
                tabs.ApplyTemplate();
                var host = (AnimatedContentControl)tabs.Template.FindName("PART_AnimatedContent", tabs);
                host.ApplyTemplate();
                window.UpdateLayout();

                descriptor.AddValueChanged(tabs, record);
                tabs.SelectedIndex = 1;
                WaitUntil(() => host.IsTransitioning && ReferenceEquals(tabs.DisplayedContent, second));

                tabs.SelectedIndex = 2;
                tabs.SelectedIndex = 0;

                Assert.That(tabs.SelectedContent, Is.SameAs(first));
                Assert.That(tabs.DisplayedContent, Is.SameAs(second));
                Assert.That(host.IsTransitioning, Is.True);

                if (animation == ContentControlAnimation.LiveSlideToLeft)
                {
                    // Drain the selection publication before the next render;
                    // it must not wait for the previous animation to complete.
                    tabs.Dispatcher.Invoke(new Action(() => { }), DispatcherPriority.Render);
                    Assert.That(tabs.DisplayedContent, Is.SameAs(first));
                }

                WaitUntil(() => ReferenceEquals(tabs.DisplayedContent, first) && !host.IsTransitioning);
                Assert.That(published, Is.EqualTo(new[] { second, first }));
            }
            finally
            {
                descriptor.RemoveValueChanged(tabs, record);
                window.Close();
            }
        }

        private static void WaitUntil(Func<bool> predicate)
        {
            if (predicate())
                return;

            var frame = new DispatcherFrame();
            var deadline = DateTime.UtcNow.AddSeconds(5);
            var timer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(10)
            };

            timer.Tick += (sender, args) =>
            {
                if (predicate() || DateTime.UtcNow >= deadline)
                    frame.Continue = false;
            };

            try
            {
                timer.Start();
                Dispatcher.PushFrame(frame);
            }
            finally
            {
                timer.Stop();
            }

            Assert.That(predicate(), Is.True, "The requested tab transition did not complete.");
        }

        [Test]
        public void LiveSlideDirectionFollowsTabOrder()
        {
            var tabs = new UIUnderlineTabControl { ContentAnimation = ContentControlAnimation.LiveSlideToLeft };
            tabs.Items.Add(new TabItem { Content = new object() });
            tabs.Items.Add(new TabItem { Content = new object() });

            tabs.SelectedIndex = 0;
            tabs.SelectedIndex = 1;
            Assert.That(tabs.EffectiveContentAnimation, Is.EqualTo(ContentControlAnimation.LiveSlideToLeft));

            tabs.SelectedIndex = 0;
            Assert.That(tabs.EffectiveContentAnimation, Is.EqualTo(ContentControlAnimation.LiveSlideToRight));
        }

        [Test]
        public void UpdatingSelectedContentDoesNotRequireAnotherSelection()
        {
            var tabs = new UIUnderlineTabControl();
            var tab = new TabItem { Content = new object() };
            tabs.Items.Add(tab);
            tabs.SelectedIndex = 0;

            var replacement = new object();
            tab.Content = replacement;

            Assert.That(tabs.DisplayedContent, Is.SameAs(replacement));
        }
    }
}
