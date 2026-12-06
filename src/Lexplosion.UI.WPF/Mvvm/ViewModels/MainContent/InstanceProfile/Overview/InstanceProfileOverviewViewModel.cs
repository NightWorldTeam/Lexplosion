using Lexplosion.Logic.Management.Instances;
using Lexplosion.Logic.Lifecycle;
using Lexplosion.Logic.Objects;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using Lexplosion.UI.WPF.Services.Descriptions;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.InstanceProfile
{
	// No MarkdownWPF or WebView2 dependencies. Data and loading state only.
	public sealed class InstanceProfileOverviewModel : ViewModelBase
	{
		private readonly Action<bool> _changeLoadingStatus;
		private InstanceData _fullData;
		private Task _loadTask;
		private bool _detached;
		private string _overviewDescription = string.Empty;
		private bool _isDescriptionReady;

		public InstanceModelBase InstanceModel { get; }
		// _fullData is the full project response, not the summary/PageData.
		public InstanceData InstanceData => _fullData ?? InstanceModel.PageData;
		public BaseInstanceData BaseInstanceData => InstanceModel.BaseData;
		public bool IsLocal { get; }
		public InstanceSource DescriptionSource => InstanceModel.Source;
		public InstanceData AdditionalData => _fullData;
        // Data displayed by XAML and reused when building the HTML document.
        public string Author => string.IsNullOrWhiteSpace(BaseInstanceData?.Author)
            ? "—" : BaseInstanceData.Author;

        public string Updated
        {
            get
            {
                string value = _fullData?.LastUpdate ?? InstanceModel.PageData?.LastUpdate;
                if (string.IsNullOrWhiteSpace(value))
                    return "—";
                return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out var date)
                    ? date.ToString("dd MMM yyyy", CultureInfo.CurrentCulture)
                    : value;
            }
        }

        public string[] Categories
        {
            get
            {
                IEnumerable<IProjectCategory> source = _fullData?.Categories ??
                    InstanceModel.PageData?.Categories ?? BaseInstanceData?.Categories;
                if (source == null)
                    return new[] { "—" };

                string[] values = source.Take(16)
                    .Where(category => category != null && !string.IsNullOrWhiteSpace(category.Name))
                    .Select(category => category.Name)
                    .ToArray();
                return values.Length == 0 ? new[] { "—" } : values;
            }
        }

        private void NotifyMetadataChanged()
        {
            OnPropertyChanged(nameof(Author));
            OnPropertyChanged(nameof(Updated));
            OnPropertyChanged(nameof(Categories));
        }

		public string OverviewDescription => _overviewDescription;
		public bool IsDescriptionReady => _isDescriptionReady;

		public InstanceProfileOverviewModel(InstanceModelBase instanceModel, Action<bool> changeLoadingStatus)
		{
			InstanceModel = instanceModel ?? throw new ArgumentNullException(nameof(instanceModel));
			_changeLoadingStatus = changeLoadingStatus;
			IsLocal = instanceModel.IsLocal || instanceModel.Source == InstanceSource.Nightworld;

			OverviewDiagnostics.Info("Model created; source=" + DescriptionSource +
				"; local=" + IsLocal + "; pageData=" + (instanceModel.PageData != null) +
				"; baseDescriptionLength=" + (instanceModel.BaseData?.Description?.Length ?? 0));

			instanceModel.DataChanged += OnDataChanged;
			if (IsLocal)
			{
				SetDescription(SelectDescription(), "local");
				_changeLoadingStatus?.Invoke(false);
			}
		}

		internal void Detach()
		{
			_detached = true;
			InstanceModel.DataChanged -= OnDataChanged;
			_fullData = null;
			_loadTask = null;
		}

		public Task EnsureLoadedAsync(CancellationToken cancellationToken)
		{
			if (_detached || IsLocal)
				return Task.CompletedTask;

			if (_loadTask == null || _loadTask.IsCanceled || _loadTask.IsFaulted)
				_loadTask = LoadDescriptionAsync(cancellationToken);

			return _loadTask;
		}

		private async Task LoadDescriptionAsync(CancellationToken cancellationToken)
		{
			OverviewDiagnostics.Info("Full data request started via InstanceModel.GetFullInfoAsync");
			try
			{
				var data = await InstanceModel.GetFullInfoAsync();
				await Dispatcher.Yield(DispatcherPriority.Background);
				cancellationToken.ThrowIfCancellationRequested();
				if (_detached)
					return;

				_fullData = data;
				OverviewDiagnostics.Info("_fullData fetched via InstanceModel.GetFullInfoAsync: null=" +
					(_fullData == null) + "; Description length=" +
					(_fullData?.Description?.Length ?? 0) +
					"; PageData.Description length=" +
					(InstanceModel.PageData?.Description?.Length ?? 0));
				OnPropertyChanged(nameof(AdditionalData));
				OnPropertyChanged(nameof(InstanceData));
				NotifyMetadataChanged();
				SetDescription(SelectDescription(), "full-data/fallback");
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex)
			{
				OverviewDiagnostics.Error("Full data request", ex);
				if (!_detached)
					SetDescription(SelectDescription(), "error-fallback");
			}
			finally
			{
				if (!_detached)
					_changeLoadingStatus?.Invoke(false);

				OverviewDiagnostics.Info("Full data loading indicator finished");
			}
		}

		private string SelectDescription()
		{
			// PRIMARY: the backend's full response. Do not render the short Summary
			// while this response is still loading.
			if (!string.IsNullOrWhiteSpace(_fullData?.Description))
				return _fullData.Description;
			if (!string.IsNullOrWhiteSpace(InstanceModel.PageData?.Description))
				return InstanceModel.PageData.Description;
			if (!string.IsNullOrWhiteSpace(BaseInstanceData?.Description))
				return BaseInstanceData.Description;
			return BaseInstanceData?.Summary ?? string.Empty;
		}

		private void SetDescription(string value, string reason)
		{
			_overviewDescription = value ?? string.Empty;
			_isDescriptionReady = true;
			OverviewDiagnostics.Info("Description ready; origin=" + reason +
				"; length=" + _overviewDescription.Length);
			OnPropertyChanged(nameof(OverviewDescription));
			OnPropertyChanged(nameof(IsDescriptionReady));
		}

		private void OnDataChanged()
		{
			OnPropertyChanged(nameof(BaseInstanceData));
			NotifyMetadataChanged();
			OverviewDiagnostics.Info("Instance DataChanged; local=" + IsLocal +
				"; pageDescriptionLength=" + (InstanceModel.PageData?.Description?.Length ?? 0));
			if (IsLocal)
				SetDescription(SelectDescription(), "local-edited");
			// In case details arrived later through PageData, upgrade a summary-only fallback.
			else if (_isDescriptionReady && _fullData?.Description == null &&
					 !string.IsNullOrWhiteSpace(InstanceModel.PageData?.Description))
				SetDescription(SelectDescription(), "late-page-data");
		}
	}

	public sealed class InstanceProfileOverviewViewModel : ViewModelBase, IAsyncLoadable
	{
		public InstanceProfileOverviewModel Model { get; }

		public InstanceProfileOverviewViewModel(InstanceModelBase instanceModel, Action<bool> changeLoadingStatus)
		{
			Model = new InstanceProfileOverviewModel(instanceModel, changeLoadingStatus);
		}

		public Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
		{
			return Model.EnsureLoadedAsync(cancellationToken);
		}
	}
}
