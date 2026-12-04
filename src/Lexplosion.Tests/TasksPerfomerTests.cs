using System;
using System.Threading;
using System.Threading.Tasks;
using Lexplosion.Tools;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class TasksPerfomerTests
    {
        [TestCase(0)]
        [TestCase(3)]
        [TestCase(100)]
        public void WaitEndWaitsForSubmittedTasks(int count)
        {
            var performer = new TasksPerfomer(4);
            int completed = 0;

            for (int i = 0; i < count; i++)
            {
                performer.ExecuteTask(() => Interlocked.Increment(ref completed));
            }

            Assert.That(Task.Run(performer.WaitEnd).Wait(TimeSpan.FromSeconds(10)), Is.True);
            Assert.That(completed, Is.EqualTo(count));
        }

        [Test]
        public void WaitEndDoesNotReturnBeforeRunningTaskCompletes()
        {
            var performer = new TasksPerfomer(2);
            using var release = new ManualResetEventSlim(false);
            performer.ExecuteTask(() => release.Wait());
            var wait = Task.Run(performer.WaitEnd);

            try
            {
                Assert.That(wait.Wait(TimeSpan.FromMilliseconds(100)), Is.False);
            }
            finally
            {
                release.Set();
            }

            Assert.That(wait.Wait(TimeSpan.FromSeconds(5)), Is.True);
        }

        [Test]
        public void WorkerFailureIsReportedAfterOtherTasksComplete()
        {
            var performer = new TasksPerfomer(2);
            int completed = 0;
            performer.ExecuteTask(() => throw new InvalidOperationException("test"));
            performer.ExecuteTask(() => Interlocked.Increment(ref completed));

            var exception = Assert.Throws<AggregateException>(performer.WaitEnd);
            Assert.That(exception.InnerExceptions[0], Is.TypeOf<InvalidOperationException>());
            Assert.That(completed, Is.EqualTo(1));
        }
    }
}
