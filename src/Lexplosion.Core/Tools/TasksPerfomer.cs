using System;
using System.Collections.Concurrent;
using System.Threading;

namespace Lexplosion.Tools
{
	class TasksPerfomer
	{
		private readonly SemaphoreSlim _sem;
		private readonly int _threadsCount;
		private readonly ConcurrentQueue<Exception> _errors = new();

		public TasksPerfomer(int threadsCount)
		{
			_threadsCount = threadsCount;
			_sem = new SemaphoreSlim(threadsCount, threadsCount);
		}

		public void ExecuteTask(ThreadStart task)
		{
			_sem.Wait();
			try
			{
				var thread = new Thread(() =>
				{
					try
					{
						task();
					}
					catch (Exception ex)
					{
						_errors.Enqueue(ex);
					}
					finally
					{
						_sem.Release();
					}
				});

#if DEBUG
				thread.Name = $"TasksPerfomer ({GetHashCode()}) thread {thread.GetHashCode()}";
#endif
				thread.Start();
			}
			catch
			{
				_sem.Release();
				throw;
			}
		}

		/// <summary>
		/// Вызывается после постановки задач. Ожидает все запущенные задачи, даже если часть была пропущена при отмене.
		/// </summary>
		public void WaitEnd()
		{
			for (int i = 0; i < _threadsCount; i++)
			{
				_sem.Wait();
			}

			_sem.Release(_threadsCount);

			if (!_errors.IsEmpty)
				throw new AggregateException(_errors);
		}
	}
}
