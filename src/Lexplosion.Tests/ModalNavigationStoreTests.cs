using Lexplosion.UI.WPF.Core.Modal;
using Lexplosion.UI.WPF.Stores;
using NUnit.Framework;

namespace Lexplosion.Tests;

public sealed class ModalNavigationStoreTests
{
    [Test]
    public void SuspendAndResumePreserveModalWithoutClosingIt()
    {
        var store = new ModalNavigationStore();
        var modal = new TestModal();
        int closed = 0;
        modal.Closed += () => closed++;

        store.Open(modal);
        Assert.That(store.Suspend(modal), Is.True);
        Assert.That(store.CurrentViewModel, Is.Null);
        Assert.That(store.SuspendedViewModel, Is.SameAs(modal));
        Assert.That(closed, Is.Zero);

        var other = new TestModal();
        store.Open(other);
        Assert.That(store.Resume(), Is.False);
        Assert.That(store.Suspend(other), Is.False);
        store.Close();

        Assert.That(store.Resume(), Is.True);
        Assert.That(store.CurrentViewModel, Is.SameAs(modal));
        Assert.That(store.SuspendedViewModel, Is.Null);
        Assert.That(closed, Is.Zero);

        modal.CloseCommand.Execute(null);
        Assert.That(store.CurrentViewModel, Is.Null);
        Assert.That(closed, Is.EqualTo(1));
    }

    [Test]
    public void ReplacedModalCannotCloseCurrentModal()
    {
        var store = new ModalNavigationStore();
        var first = new TestModal();
        var second = new TestModal();

        store.Open(first);
        store.Open(second);
        first.CloseCommand.Execute(null);

        Assert.That(store.CurrentViewModel, Is.SameAs(second));

        store.Open(first);
        second.CloseCommand.Execute(null);

        Assert.That(store.CurrentViewModel, Is.SameAs(first));
        first.CloseCommand.Execute(null);
        Assert.That(store.CurrentViewModel, Is.Null);
    }

    [Test]
    public void ReopeningCurrentModalDoesNotDuplicateSubscriptions()
    {
        var store = new ModalNavigationStore();
        var modal = new TestModal();
        int opened = 0;
        int closed = 0;
        store.Opened += () => opened++;
        modal.Closed += () => closed++;

        store.Open(modal);
        store.Open(modal);
        modal.CloseCommand.Execute(null);

        Assert.That(opened, Is.EqualTo(1));
        Assert.That(closed, Is.EqualTo(1));

        var other = new TestModal();
        store.Open(other);
        modal.CloseCommand.Execute(null);
        Assert.That(store.CurrentViewModel, Is.SameAs(other));
    }

    [Test]
    public void SuspendedModalCannotCloseInterveningModal()
    {
        var store = new ModalNavigationStore();
        var modal = new TestModal();
        var other = new TestModal();

        store.Open(modal);
        Assert.That(store.Suspend(modal), Is.True);
        store.Open(other);
        modal.CloseCommand.Execute(null);

        Assert.That(store.CurrentViewModel, Is.SameAs(other));
        store.Close();
        Assert.That(store.Resume(), Is.True);
        Assert.That(store.CurrentViewModel, Is.SameAs(modal));
    }

    private sealed class TestModal : ModalViewModelBase
    {
    }
}
