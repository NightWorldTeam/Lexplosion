using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Lexplosion.UI.WPF.Core
{
    /// <summary>
    /// Session-local, disk-backed log history. Both the text and its row index live on disk.
    /// Only a bounded producer queue and one requested page are retained in memory.
    /// </summary>
    public sealed class ConsoleLogStore : IDisposable
    {
        public const int PageSize = 500;
        public const int QueueCapacity = 4096;
        public const int CopyCharacterLimit = 4_000_000;
        private const int ScanBlockSize = 512;

        private readonly string _dataPath;
        private readonly string _indexPath;
        private readonly BlockingCollection<string> _pending = new(QueueCapacity);
        private readonly CancellationTokenSource _stop = new();
        private long _count;
        private Exception? _failure;
        private int _disposed;

        public long Count => Interlocked.Read(ref _count);
        public Exception? Failure => Volatile.Read(ref _failure);
        public Task Completion { get; }

        public ConsoleLogStore()
        {
            string path = Path.Combine(Path.GetTempPath(), "Lexplosion-console-" + Guid.NewGuid().ToString("N"));
            _dataPath = path + ".data";
            _indexPath = path + ".index";

            // Create both files before publishing the store to producers.
            var data = CreateFile(_dataPath);
            try
            {
                var index = CreateFile(_indexPath);
                Completion = Task.Run(() => WritePending(data, index));
            }
            catch
            {
                data.Dispose();
                throw;
            }
        }

        private static FileStream CreateFile(string path)
        {
            return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.DeleteOnClose);
        }

        private static FileStream OpenRead(string path)
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 64 * 1024);
        }

        /// <summary>
        /// Applies backpressure when disk writes cannot keep up. Closing or a storage
        /// failure releases blocked producers instead of leaving the process waiting.
        /// </summary>
        public bool Append(string message)
        {
            if (Volatile.Read(ref _disposed) != 0 || Failure != null)
                return false;

            try
            {
                _pending.Add(message, _stop.Token);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private void WritePending(FileStream data, FileStream index)
        {
            try
            {
                using (data)
                using (index)
                using (var writer = new BinaryWriter(data, Encoding.UTF8, true))
                using (var offsets = new BinaryWriter(index, Encoding.UTF8, true))
                {
                    long written = 0;
                    while (_pending.TryTake(out var message, Timeout.Infinite, _stop.Token))
                    {
                        int batch = 0;
                        do
                        {
                            offsets.Write(data.Position);
                            writer.Write(message);
                            written++;
                            batch++;
                        }
                        while (batch < 256 && _pending.TryTake(out message));

                        // Readers may only see rows for which both streams have been flushed.
                        writer.Flush();
                        offsets.Flush();
                        Interlocked.Exchange(ref _count, written);
                    }
                }
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                Volatile.Write(ref _failure, error);
                _stop.Cancel();
            }
        }

        /// <summary>
        /// Reads at most one page, scanning the full history in either direction.
        /// A reverse scan reads bounded blocks sequentially to avoid one disk seek per line.
        /// Boundary is inclusive for forward reads and exclusive for backward reads.
        /// </summary>
        public ConsoleLogPage? ReadPage(long boundary, bool backward, string query, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
                return null;

            long count = Count;
            boundary = Math.Max(0, Math.Min(boundary, count));
            var rows = new List<ConsoleLog>(PageSize);
            long first = boundary;
            long last = boundary;

            if (count == 0)
                return new ConsoleLogPage(rows, first, last, count);

            using var data = OpenRead(_dataPath);
            using var index = OpenRead(_indexPath);
            using var reader = new BinaryReader(data, Encoding.UTF8, true);
            using var offsets = new BinaryReader(index, Encoding.UTF8, true);

            long cursor = boundary;
            while (rows.Count < PageSize && (backward ? cursor > 0 : cursor < count))
            {
                if (cancellationToken.IsCancellationRequested)
                    return null;
                long start = backward ? Math.Max(0, cursor - ScanBlockSize) : cursor;
                int length = (int)(backward ? cursor - start : Math.Min(ScanBlockSize, count - start));

                index.Position = start * sizeof(long);
                data.Position = offsets.ReadInt64();

                if (backward)
                {
                    var block = new string[length];
                    for (int i = 0; i < length; i++)
                    {
                        if (cancellationToken.IsCancellationRequested)
                            return null;
                        block[i] = reader.ReadString();
                    }

                    for (int i = length - 1; i >= 0 && rows.Count < PageSize; i--)
                    {
                        AddMatch(block[i], start + i);
                    }

                    cursor = start;
                }
                else
                {
                    for (int i = 0; i < length && rows.Count < PageSize; i++)
                    {
                        if (cancellationToken.IsCancellationRequested)
                            return null;
                        AddMatch(reader.ReadString(), start + i);
                    }

                    cursor = start + length;
                }
            }

            if (backward)
                rows.Reverse();

            return new ConsoleLogPage(rows, first, last, count);

            void AddMatch(string message, long row)
            {
                if (query.Length != 0 && message.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    return;

                if (rows.Count == 0)
                {
                    first = row;
                    last = row + 1;
                }
                else
                {
                    first = Math.Min(first, row);
                    last = Math.Max(last, row + 1);
                }

                rows.Add(new ConsoleLog(message));
            }
        }

        /// <summary>
        /// Builds a temporary disk index of matching message offsets. Search results
        /// are addressable by ordinal without retaining every match in memory.
        /// </summary>
        public ConsoleSearchIndex? CreateSearchIndex(string query, CancellationToken cancellationToken)
        {
            long count = Count;
            string path = Path.Combine(Path.GetTempPath(), "Lexplosion-search-" + Guid.NewGuid().ToString("N"));
            if (cancellationToken.IsCancellationRequested)
                return null;

            var matches = CreateFile(path);
            bool completed = false;

            try
            {
                long matched = 0;
                using (var writer = new BinaryWriter(matches, Encoding.UTF8, true))
                using (var data = OpenRead(_dataPath))
                using (var reader = new BinaryReader(data, Encoding.UTF8, true))
                {
                    for (long i = 0; i < count; i++)
                    {
                        if (cancellationToken.IsCancellationRequested)
                            return null;
                        long offset = data.Position;
                        string message = reader.ReadString();
                        if (message.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                            continue;

                        writer.Write(offset);
                        matched++;
                    }

                    writer.Flush();
                }

                completed = true;
                return new ConsoleSearchIndex(matches, matched, count);
            }
            finally
            {
                if (!completed)
                    matches.Dispose();
            }
        }

        /// <summary>
        /// Reads a bounded contiguous range of matching rows from a search snapshot.
        /// </summary>
        public ConsoleLogPage? ReadSearchPage(ConsoleSearchIndex search, long start, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
                return null;

            long count = search.Count;
            start = Math.Max(0, Math.Min(start, count));
            var rows = new List<ConsoleLog>(PageSize);

            using var data = OpenRead(_dataPath);
            using var index = OpenRead(search.Path);
            using var reader = new BinaryReader(data, Encoding.UTF8, true);
            using var offsets = new BinaryReader(index, Encoding.UTF8, true);
            index.Position = start * sizeof(long);

            for (long row = start; row < count && rows.Count < PageSize; row++)
            {
                if (cancellationToken.IsCancellationRequested)
                    return null;
                long offset = offsets.ReadInt64();
                if (data.Position != offset)
                    data.Position = offset;

                rows.Add(new ConsoleLog(reader.ReadString()));
            }

            return new ConsoleLogPage(rows, start, start + rows.Count, count);
        }

        /// <summary>
        /// Copies a stable snapshot directly to a writer, without building the full text in RAM.
        /// </summary>
        public void Export(TextWriter output, CancellationToken cancellationToken)
        {
            long count = Count;
            if (count == 0)
                return;

            using var data = OpenRead(_dataPath);
            using var reader = new BinaryReader(data);
            for (long i = 0; i < count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                output.WriteLine(reader.ReadString());
            }
        }

        public string CopyText(CancellationToken cancellationToken)
        {
            using var output = new LimitedStringWriter();
            Export(output, cancellationToken);
            return output.ToString();
        }

        private sealed class LimitedStringWriter : StringWriter
        {
            public override void WriteLine(string value)
            {
                if (GetStringBuilder().Length + (long)value.Length + NewLine.Length > CopyCharacterLimit)
                    throw new InvalidOperationException("Console clipboard limit exceeded.");

                base.WriteLine(value);
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            // The worker owns the files; closing the window never waits for disk I/O.
            _stop.Cancel();
        }
    }

    public sealed class ConsoleSearchIndex : IDisposable
    {
        private readonly FileStream _file;

        internal string Path => _file.Name;
        public long Count { get; }
        public long SourceCount { get; }

        internal ConsoleSearchIndex(FileStream file, long count, long sourceCount)
        {
            _file = file;
            Count = count;
            SourceCount = sourceCount;
        }

        public void Dispose()
        {
            _file.Dispose();
        }
    }

    public sealed class ConsoleLogPage
    {
        public IReadOnlyList<ConsoleLog> Rows { get; }
        public long Start { get; }
        public long End { get; }
        public long Total { get; }

        internal ConsoleLogPage(IReadOnlyList<ConsoleLog> rows, long start, long end, long total)
        {
            Rows = rows;
            Start = start;
            End = end;
            Total = total;
        }
    }
}
