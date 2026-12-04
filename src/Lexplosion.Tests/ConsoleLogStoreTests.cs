using System;
using System.IO;
using System.Diagnostics;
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
            Assert.That(store.ReadPage(0, false, "missing", cancellation.Token), Is.Null);
            Assert.That(store.ReadPage(1, true, "missing", cancellation.Token), Is.Null);
            Assert.That(store.CreateSearchIndex("line", cancellation.Token), Is.Null);

            using var search = store.CreateSearchIndex("line", CancellationToken.None);
            Assert.That(store.ReadSearchPage(search, 0, cancellation.Token), Is.Null);

            store.Dispose();
            Assert.That(store.Append("late"), Is.False);
            Assert.That(store.Completion.Wait(TimeSpan.FromSeconds(5)), Is.True);
        }

        [Test]
        public void SearchCanPageInBothDirectionsWithoutSkippingMatches()
        {
            using var store = new ConsoleLogStore();
            const int count = 2500;
            for (int i = 0; i < count; i++)
                store.Append(i % 2 == 0 ? $"match {i}" : $"other {i}");

            Assert.That(SpinWait.SpinUntil(() => store.Count == count, TimeSpan.FromSeconds(5)), Is.True);
            var last = store.ReadPage(long.MaxValue, true, "match", CancellationToken.None);
            var previous = store.ReadPage(last.Start, true, "match", CancellationToken.None);
            var next = store.ReadPage(previous.End, false, "match", CancellationToken.None);

            Assert.That(last.Rows.Count, Is.EqualTo(ConsoleLogStore.PageSize));
            Assert.That(previous.End, Is.LessThanOrEqualTo(last.Start));
            Assert.That(next.Rows.Select(row => row.Message), Is.EqualTo(last.Rows.Select(row => row.Message)));
        }

        [Test]
        public void SearchIndexSupportsRandomAccessWithoutLoadingAllMatches()
        {
            using var store = new ConsoleLogStore();
            for (int i = 0; i < 2500; i++)
                store.Append(i % 2 == 0 ? $"match {i}" : $"other {i}");

            Assert.That(SpinWait.SpinUntil(() => store.Count == 2500, TimeSpan.FromSeconds(5)), Is.True);
            using var search = store.CreateSearchIndex("MATCH", CancellationToken.None);
            Assert.That(search.Count, Is.EqualTo(1250));
            var middle = store.ReadSearchPage(search, 600, CancellationToken.None);
            Assert.That(middle.Rows.First().Message, Is.EqualTo("match 1200"));
            Assert.That(middle.Rows.Last().Message, Is.EqualTo("match 2198"));
            var tail = store.ReadSearchPage(search, 1240, CancellationToken.None);
            Assert.That(tail.Rows.Count, Is.EqualTo(10));
            Assert.That(tail.Rows.Last().Message, Is.EqualTo("match 2498"));
        }

        [Test]
        public void MillionRowsRemainPageable()
        {
            const int count = 1_000_000;
            string payload = new string('x', 120);
            using var store = new ConsoleLogStore();
            long before = GC.GetTotalMemory(true);
            var stopwatch = Stopwatch.StartNew();

            for (int i = 0; i < count; i++)
            {
                if (!store.Append($"line {i} {payload}"))
                    Assert.Fail("Log writer stopped.");
            }

            Assert.That(SpinWait.SpinUntil(() => store.Count == count, TimeSpan.FromSeconds(60)), Is.True);
            long writeMilliseconds = stopwatch.ElapsedMilliseconds;
            stopwatch.Restart();
            var page = store.ReadPage(0, false, "line 999999 ", CancellationToken.None);
            Assert.That(page.Rows.Single().Message, Is.EqualTo($"line 999999 {payload}"));
            Assert.That(page.Total, Is.EqualTo(count));

            long searchMilliseconds = stopwatch.ElapsedMilliseconds;
            using var search = store.CreateSearchIndex("line ", CancellationToken.None);
            Assert.That(search.Count, Is.EqualTo(count));
            Assert.That(store.ReadSearchPage(search, count - 1, CancellationToken.None).Rows.Single().Message,
                Is.EqualTo($"line 999999 {payload}"));

            long retained = GC.GetTotalMemory(true) - before;
            TestContext.WriteLine($"Console stress: {count:N0} rows, write {writeMilliseconds} ms, full search {searchMilliseconds} ms, managed heap delta {retained:N0} bytes.");
        }
    }
}
