using System;
using System.IO;
using System.Linq;
using System.Threading;
using Lexplosion.UI.WPF.Core;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class ConsoleLogStoreTests
    {
        [TestCase(10_000)]
        [TestCase(100_000)]
        public void PagesAndSearchReachOldRowsWithoutRetainingHistory(int count)
        {
            using var store = new ConsoleLogStore();
            for (int i = 0; i < count; i++)
            {
                Assert.That(store.Append(i % 1000 == 0 ? $"match {i}" : $"line {i}"), Is.True);
            }

            Assert.That(SpinWait.SpinUntil(() => store.Count == count, TimeSpan.FromSeconds(20)), Is.True);
            var last = store.ReadPage(long.MaxValue, true, "", CancellationToken.None);
            Assert.That(last.Rows.Count, Is.EqualTo(ConsoleLogStore.PageSize));
            Assert.That(last.Rows.Last().Message, Is.EqualTo($"line {count - 1}"));

            var first = store.ReadPage(0, false, "", CancellationToken.None);
            Assert.That(first.Rows.First().Message, Is.EqualTo("match 0"));
            Assert.That(first.End, Is.EqualTo(ConsoleLogStore.PageSize));

            var matches = store.ReadPage(long.MaxValue, true, "MATCH", CancellationToken.None);
            Assert.That(matches.Rows.Count, Is.EqualTo(count / 1000));
            Assert.That(matches.Rows.First().Message, Is.EqualTo("match 0"));
            Assert.That(matches.Rows.Last().Message, Is.EqualTo($"match {count - 1000}"));
        }

        [Test]
        public void ExportPreservesUnicodeAndOrder()
        {
            using var store = new ConsoleLogStore();
            store.Append("first");
            store.Append("кириллица 🚀");
            Assert.That(SpinWait.SpinUntil(() => store.Count == 2, TimeSpan.FromSeconds(5)), Is.True);

            using var output = new StringWriter();
            store.Export(output, CancellationToken.None);
            Assert.That(output.ToString(), Is.EqualTo("first" + Environment.NewLine + "кириллица 🚀" + Environment.NewLine));
        }

        [Test]
        public void CancelledSearchAndClosedProducerStop()
        {
            using var store = new ConsoleLogStore();
            store.Append("line");
            Assert.That(SpinWait.SpinUntil(() => store.Count == 1, TimeSpan.FromSeconds(5)), Is.True);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Assert.Throws<OperationCanceledException>(() => store.ReadPage(0, false, "missing", cancellation.Token));

            store.Dispose();
            Assert.That(store.Append("late"), Is.False);
            Assert.That(store.Completion.Wait(TimeSpan.FromSeconds(5)), Is.True);
        }

        [Test, Explicit("Disk and throughput stress test")]
        public void MillionRowsRemainPageable()
        {
            const int count = 1_000_000;
            using var store = new ConsoleLogStore();
            for (int i = 0; i < count; i++)
            {
                if (!store.Append($"line {i}"))
                    Assert.Fail("Log writer stopped.");
            }

            Assert.That(SpinWait.SpinUntil(() => store.Count == count, TimeSpan.FromSeconds(60)), Is.True);
            var page = store.ReadPage(0, false, "line 999999", CancellationToken.None);
            Assert.That(page.Rows.Single().Message, Is.EqualTo("line 999999"));
            Assert.That(page.Total, Is.EqualTo(count));
        }
    }
}
