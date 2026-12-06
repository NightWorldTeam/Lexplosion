using System;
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
        public const int QueueCharacterLimit = 4 * 1024 * 1024;
        public const int CopyCharacterLimit = 4_000_000;
        private const int ScanBlockSize = 512;

        private readonly string _dataPath;
        private readonly string _indexPath;
        private readonly object _queueLock = new();
        private readonly Queue<string> _pending = new();
        private long _pendingCharacters;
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
            if (message == null)
                throw new ArgumentNullException(nameof(message));

            lock (_queueLock)
            {
                // A single oversized message is accepted when the queue is empty.
                // Never drop or truncate a log line to enforce the queue budget.
                while (_disposed == 0 && Failure == null && _pending.Count != 0 &&
                    (_pending.Count >= QueueCapacity || _pendingCharacters + message.Length > QueueCharacterLimit))
                {
                    Monitor.Wait(_queueLock);
                }

                if (_disposed != 0 || Failure != null)
                    return false;

                _pending.Enqueue(message);
                _pendingCharacters += message.Length;
                Monitor.PulseAll(_queueLock);
                return true;
            }
        }

        private bool TryTake(out string message, bool wait)
        {
            lock (_queueLock)
            {
                while (wait && _disposed == 0 && _pending.Count == 0)
                {
                    Monitor.Wait(_queueLock);
                }

                if (_disposed != 0 || _pending.Count == 0)
                {
                    message = string.Empty;
                    return false;
                }

                message = _pending.Dequeue();
                _pendingCharacters -= message.Length;
                Monitor.PulseAll(_queueLock);
                return true;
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
                    while (TryTake(out var message, true))
                    {
                        int batch = 0;
                        do
                        {
                            offsets.Write(data.Position);
                            writer.Write(message);
                            written++;
                            batch++;
                        }
                        while (batch < 256 && TryTake(out message, false));

                        // Readers may only see rows for which both streams have been flushed.
                        writer.Flush();
                        offsets.Flush();
                        Interlocked.Exchange(ref _count, written);
                    }
                }
            }
            catch (Exception error)
            {
                Volatile.Write(ref _failure, error);
                StopQueue();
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
            if (cancellationToken.IsCancellationRequested)
                return null;

            string path = Path.Combine(Path.GetTempPath(), "Lexplosion-search-" + Guid.NewGuid().ToString("N"));
            var search = new ConsoleSearchIndex(CreateFile(path), query);
            bool completed = false;

            try
            {
                completed = UpdateSearchIndex(search, cancellationToken);
                return completed ? search : null;
            }
            finally
            {
                if (!completed)
                    search.Dispose();
            }
        }

        /// <summary>
        /// Appends matches from newly committed rows. The caller serializes updates
        /// and disposal of the index. Cancellation leaves the previous snapshot intact.
        /// </summary>
        public bool UpdateSearchIndex(ConsoleSearchIndex search, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested)
                return false;

            long count = Count;
            long start = search.SourceCount;
            if (start >= count)
                return true;

            long matched = search.Count;
            var matches = search.Stream;
            long originalLength = matched * sizeof(long);
            bool completed = false;

            try
            {
                using var data = OpenRead(_dataPath);
                using var index = OpenRead(_indexPath);
                using var reader = new BinaryReader(data, Encoding.UTF8, true);
                using var offsets = new BinaryReader(index, Encoding.UTF8, true);
                using var writer = new BinaryWriter(matches, Encoding.UTF8, true);

                index.Position = start * sizeof(long);
                data.Position = offsets.ReadInt64();
                matches.Position = originalLength;

                for (long i = start; i < count; i++)
                {
                    if (cancellationToken.IsCancellationRequested)
                        return false;

                    long offset = data.Position;
                    if (reader.ReadString().IndexOf(search.Query, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;

                    writer.Write(offset);
                    matched++;
                }

                writer.Flush();
                if (cancellationToken.IsCancellationRequested)
                    return false;

                search.Publish(matched, count);
                completed = true;
                return true;
            }
            finally
            {
                if (!completed)
                    matches.SetLength(originalLength);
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
            // The worker owns the files; closing the window never waits for disk I/O.
            StopQueue();
        }

        private void StopQueue()
        {
            lock (_queueLock)
            {
                _disposed = 1;
                _pending.Clear();
                _pendingCharacters = 0;
                Monitor.PulseAll(_queueLock);
            }
        }
    }

    public sealed class ConsoleSearchIndex : IDisposable
    {
        private readonly FileStream _file;

        private long _count;
        private long _sourceCount;

        internal string Path => _file.Name;
        internal FileStream Stream => _file;
        internal string Query { get; }
        public long Count => Interlocked.Read(ref _count);
        public long SourceCount => Interlocked.Read(ref _sourceCount);

        internal ConsoleSearchIndex(FileStream file, string query)
        {
            _file = file;
            Query = query;
        }

        internal void Publish(long count, long sourceCount)
        {
            Interlocked.Exchange(ref _count, count);
            Interlocked.Exchange(ref _sourceCount, sourceCount);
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
