using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Stores;
using NUnit.Framework;
using System;

namespace Lexplosion.Tests;

public sealed class NavigationStoreTests
{
    [Test]
    public void ReplacingPageDisposesOnlyPreviousPage()
    {
        var store = new NavigationStore();
        var first = new TemporaryPage();
        var second = new TemporaryPage();
        store.CurrentViewModel = first;
        store.CurrentViewModel = second;

        Assert.That(first.DisposeCount, Is.EqualTo(1));
        Assert.That(second.DisposeCount, Is.Zero);
        Assert.That(store.CurrentViewModel, Is.SameAs(second));

        store.CurrentViewModel = null;
        Assert.That(second.DisposeCount, Is.EqualTo(1));
    }

    [Test]
    public void SelectingSamePageDoesNotDisposeIt()
    {
        var store = new NavigationStore();
        var page = new TemporaryPage();
        store.CurrentViewModel = page;
        store.CurrentViewModel = page;

        Assert.That(page.DisposeCount, Is.Zero);
    }

    private sealed class TemporaryPage : ViewModelBase, IDisposable
    {
        public int DisposeCount { get; private set; }

        public void Dispose()
        {
            DisposeCount++;
        }
    }
}
