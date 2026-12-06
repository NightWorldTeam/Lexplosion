using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu;
using NUnit.Framework;

namespace Lexplosion.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public sealed class LibraryDeletionAnimationTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void RowKeepsItsSpaceUntilDisintegrationEnds(bool cancel)
    {
        var row = new Border { Height = 100, Background = Brushes.Blue };
        var following = new Border { Height = 100 };
        var panel = new StackPanel();
        panel.Children.Add(row);
        panel.Children.Add(following);

        var window = new Window
        {
            Width = 400,
            Height = 300,
            ShowInTaskbar = false,
            ShowActivated = false,
            Content = new AdornerDecorator { Child = panel }
        };

        try
        {
            window.Show();
            window.UpdateLayout();

            var type = typeof(LibraryViewBase).Assembly.GetType("Lexplosion.UI.WPF.Core.Animations.DisintegrationEffect", true)!;
            var start = type.GetMethod("TryStart", BindingFlags.Public | BindingFlags.Static)!;
            using var effect = (IDisposable)start.Invoke(null, new object[] { row, panel })!;
            Assert.That(effect, Is.Not.Null);

            var completion = (Task)type.GetProperty("Completion")!.GetValue(effect)!;
            WaitFor(() => row.Opacity == 0);

            Assert.That(completion.IsCompleted, Is.False);
            Assert.That(row.ActualHeight, Is.EqualTo(100));
            Assert.That(following.TranslatePoint(new Point(), panel).Y, Is.EqualTo(100));

            if (cancel)
            {
                effect.Dispose();
                window.UpdateLayout();

                Assert.That(completion.IsCompleted, Is.True);
                Assert.That(row.Opacity, Is.EqualTo(1));
                Assert.That(row.ActualHeight, Is.EqualTo(100));
                return;
            }

            type.GetMethod("Finish", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(effect, null);
            Assert.That(completion.IsCompleted, Is.False);

            WaitFor(() => completion.IsCompleted);
            window.UpdateLayout();

            Assert.That(row.Opacity, Is.Zero);
            Assert.That(row.ActualHeight, Is.EqualTo(0).Within(1));
            Assert.That(following.TranslatePoint(new Point(), panel).Y, Is.EqualTo(0).Within(1));

            panel.Children.Remove(row);
            effect.Dispose();
            window.UpdateLayout();

            Assert.That(row.Height, Is.EqualTo(100));
            Assert.That(row.Opacity, Is.EqualTo(1));
            Assert.That(following.TranslatePoint(new Point(), panel).Y, Is.EqualTo(0));
        }
        finally
        {
            window.Close();
        }
    }

    private static void WaitFor(Func<bool> condition)
    {
        var frame = new DispatcherFrame();
        var deadline = DateTime.UtcNow.AddSeconds(4);
        var timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(15)
        };

        timer.Tick += (sender, args) =>
        {
            if (condition() || DateTime.UtcNow >= deadline)
                frame.Continue = false;
        };

        timer.Start();
        try
        {
            if (!condition())
                Dispatcher.PushFrame(frame);
        }
        finally
        {
            timer.Stop();
        }

        Assert.That(condition(), Is.True);
    }
}
