using Lexplosion.Logic.Management;
using Lexplosion.Logic.Lifecycle;
using Lexplosion.Logic.Objects;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Tools;
using Lexplosion.UI.WPF.Mvvm.Models.InstanceControllers;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.MainMenu;

/// <summary>
/// View model for maximized Home. The list and filters share CatalogViewModel,
/// while popular recommendations use a separate in-memory cache.
/// </summary>
public sealed class HomeViewModel : ViewModelBase, IAsyncLoadable
{
	private readonly IInstanceController _featuredController;
	private bool _featuredLoaded;
	private bool _isFeaturedLoading = true;
	private Task _featuredTask;

	#region Properties


	public CatalogViewModel Catalog { get; }
	public LibraryViewModel Library { get; }

	public IEnumerable<InstanceModelBase> FeaturedInstances => _featuredController.Instances;

	public bool IsFeaturedLoading
	{
		get => _isFeaturedLoading;
		private set
		{
			if (_isFeaturedLoading == value)
				return;
			_isFeaturedLoading = value;
			OnPropertyChanged();
		}
	}

	private bool _isFilterPanelVisible = true;
	public bool IsFilterPanelVisible
	{
		get => _isFilterPanelVisible;
		set
		{
			if (_isFilterPanelVisible == value)
				return;

			_isFilterPanelVisible = value;
			OnPropertyChanged();
		}
	}


	#endregion Properties


	#region Commands


	private RelayCommand? _toggleFilterPanelCommand;
	public ICommand ToggleFilterPanelCommand
	{
		get => RelayCommand.GetCommand(ref _toggleFilterPanelCommand, () =>
		{
			IsFilterPanelVisible = !IsFilterPanelVisible;
		});
	}


	private RelayCommand? _updateInstanceCommand;
	public ICommand UpdateInstanceCommand
	{
		get => RelayCommand.GetCommand<InstanceModelBase>(ref _updateInstanceCommand, instance =>
		{
			if (instance == null)
				return;

			instance.Update();
		});
	}

	private RelayCommand? _refreshCatalogCommand;
	public ICommand RefreshCatalogCommand
	{
		get => RelayCommand.GetCommand(ref _refreshCatalogCommand, () =>
		{
			Catalog.SearchCommand.Execute(Catalog.Model.SearchFilter ?? string.Empty);
		});
	}


	#endregion Commands


	public HomeViewModel(CatalogViewModel catalog, LibraryViewModel library, IInstanceController featuredController)
	{
		Catalog = catalog;
		Library = library;
		_featuredController = featuredController;

	}

	public Task EnsureLoadedAsync(CancellationToken cancellationToken = default(CancellationToken))
	{
		if (_featuredTask == null || (!_featuredLoaded && _featuredTask.IsCompleted))
			_featuredTask = LoadFeaturedAsync(cancellationToken);

		return Task.WhenAll(Catalog.EnsureLoadedAsync(cancellationToken), _featuredTask);
	}

	private async Task LoadFeaturedAsync(CancellationToken cancellationToken)
	{
		IsFeaturedLoading = true;
		try
		{
			var search = new CurseforgeSearchParams(string.Empty, string.Empty, DefaultSearchParams.EmptyCategoriesList, 4, 0, CfSortField.Popularity);
			var result = await Runtime.ClientsManager.GetOutsideInstancesAsync(InstanceSource.Curseforge, search, cancellationToken);
			await ImageTools.PrepareImagesAsync(result.Select(client => client.Logo), cancellationToken);
			await Dispatcher.Yield(DispatcherPriority.Background);
			cancellationToken.ThrowIfCancellationRequested();

			if (_featuredController is CatalogController catalogController)
			{
				catalogController.ReplaceAll(result);
			}
			else
			{
				_featuredController.Clear();
				foreach (var instance in result)
					_featuredController.Add(instance);
			}

			_featuredLoaded = true;
			OnPropertyChanged(nameof(FeaturedInstances));
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
		}
		catch (Exception error)
		{
			Runtime.DebugWrite("Home recommendations load failed: " + error.GetType().Name);
		}
		finally
		{
			IsFeaturedLoading = false;
		}
	}
}
