using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.MainMenu;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu;

public partial class HomeView : UserControl
{
	private readonly DispatcherTimer _sliderTimer;
	private readonly List<InstanceModelBase> _featuredItems = new List<InstanceModelBase>();
	private InstanceModelBase[] _recommendationItems = Array.Empty<InstanceModelBase>();
	private const int RecommendationCount = 4;

	private int _selectedFeatureIndex;
	private DateTime _lastSlideAt = DateTime.MinValue;
	private bool _isFeatureStripHovered;
	private bool _isTransitionRunning;
	private bool _isActive;
	private bool _stickyUpdatePending;
	private INotifyPropertyChanged? _featuredNotifier;


	private HomeViewModel ViewModel
	{
		get => (HomeViewModel)DataContext;
	}


	public HomeView()
	{
		InitializeComponent();

		// Slider rotation is independent from catalog pagination and filter refreshes.
		_sliderTimer = new DispatcherTimer(DispatcherPriority.Background)
		{
			Interval = TimeSpan.FromSeconds(6)
		};
		_sliderTimer.Tick += SliderTimer_Tick;

	}

	private void HomeView_Loaded(object sender, RoutedEventArgs e)
	{
		if (!IsVisible)
			return;

		ActivateHome();
	}

	private void HomeView_Unloaded(object sender, RoutedEventArgs e)
	{
		DeactivateHome(clearVisuals: true);
	}

	private void HomeView_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
	{
		if (!IsLoaded)
			return;

		if (IsVisible)
		{
			ActivateHome();
		}
		else
		{
			// keeps the prepared feature/image bindings while the responsive
			// host is merely Collapsed. Timers and subscriptions still stop, but
			// the next breakpoint crossing does not rebuild the whole Home tree.
			DeactivateHome(clearVisuals: false);
		}
	}

	private void ActivateHome()
	{
		if (_isActive)
			return;

#if DEBUG
		using var trace = UiDebugTrace.Measure("catalog.home.activate", 0);
#endif
		_isActive = true;
		AttachFeaturedNotifier();


		// Never rebind the recommendation images merely because the catalog page changed.
		RefreshFeaturedItems(force: _featuredItems.Count == 0 && _recommendationItems.Length == 0);
		_lastSlideAt = DateTime.Now;
		_sliderTimer.Start();
		QueueStickyFilterUpdate();
	}

	private void DeactivateHome(bool clearVisuals)
	{
#if DEBUG
		using var trace = UiDebugTrace.Measure("catalog.home.deactivate", 0);
#endif
		_isActive = false;
		_sliderTimer.Stop();
		DetachFeaturedNotifier();
		StopFeatureAnimations();

		if (!clearVisuals)
			return;

		ClearFeatureVisuals();
		_featuredItems.Clear();
		_recommendationItems = Array.Empty<InstanceModelBase>();
		_selectedFeatureIndex = 0;
	}

	private void HomeView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
	{
		DetachFeaturedNotifier();
		_selectedFeatureIndex = 0;
		_featuredItems.Clear();
		_recommendationItems = Array.Empty<InstanceModelBase>();

		if (_isActive)
		{
			AttachFeaturedNotifier();

			RefreshFeaturedItems(force: true);
		}
		else
		{
			ClearFeatureVisuals();
		}

		QueueStickyFilterUpdate();
	}

	private void AttachFeaturedNotifier()
	{
		var notifier = ViewModel as INotifyPropertyChanged;
		if (ReferenceEquals(_featuredNotifier, notifier))
			return;

		DetachFeaturedNotifier();
		_featuredNotifier = notifier;
		if (_featuredNotifier != null)
			_featuredNotifier.PropertyChanged += Featured_PropertyChanged;
	}

	private void DetachFeaturedNotifier()
	{
		if (_featuredNotifier != null)
			_featuredNotifier.PropertyChanged -= Featured_PropertyChanged;
		_featuredNotifier = null;
	}

	private void Featured_PropertyChanged(object sender, PropertyChangedEventArgs e)
	{
		if (!_isActive)
			return;

		if (e.PropertyName == nameof(HomeViewModel.FeaturedInstances))
		{
			if (RefreshFeaturedItems(force: true))
				_lastSlideAt = DateTime.Now;
		}
	}

	private void HomePaginator_PageChanged(uint pageIndex)
	{
		if (!_isActive || !IsVisible || ViewModel?.Catalog?.Model == null)
			return;

		ViewModel.Catalog.Model.Paginate(pageIndex);
		const double topClearance = 64;
		var position = CatalogInstanceList.TranslatePoint(new Point(0, 0), PageScrollViewer);
		var destination = Math.Max(0, Math.Min(PageScrollViewer.ScrollableHeight,
			PageScrollViewer.VerticalOffset + position.Y - topClearance));
		PageScrollViewer.ScrollToVerticalOffset(destination);
	}

	private void PageScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
	{
		// Follow the scroll offset directly to avoid repeatedly restarting an opacity
		// animation when the viewer settles around the top boundary.
		if (HomeScrollFade != null)
			HomeScrollFade.Opacity = Math.Min(1.0, Math.Max(0.0, PageScrollViewer.VerticalOffset / 56.0));

		// Keep the sticky filter in the same scroll frame rather than one render later.
		UpdateStickyFilter();
	}

	private void CatalogBlock_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		QueueStickyFilterUpdate();
	}

	private void QueueStickyFilterUpdate()
	{
		if (!_isActive || _stickyUpdatePending || Dispatcher == null)
			return;

		_stickyUpdatePending = true;
		Dispatcher.BeginInvoke(new Action(() =>
		{
			_stickyUpdatePending = false;
			UpdateStickyFilter();
		}), DispatcherPriority.Render);
	}

	/// <summary>
	/// Keeps the compact filter card at the top of the viewport only after its
	/// normal position reaches the top. Translation is capped at the catalog end.
	/// </summary>
	private void UpdateStickyFilter()
	{
#if DEBUG
		using var trace = UiDebugTrace.Measure("catalog.home.sticky-filter", 3);
#endif
		if (!_isActive || !IsLoaded || PageScrollViewer == null || FilterPanel == null || FilterStickyAnchor == null || CatalogBlock == null)
			return;

		if (FilterPanel.Visibility != Visibility.Visible || FilterPanel.ActualHeight <= 0)
		{
			FilterStickyTranslate.Y = 0;
			return;
		}

		try
		{
			// Align with the left profile card: 16px panel padding + 32px header margin.
			const double stickyTop = 48.0;
			var anchorPoint = FilterStickyAnchor.TranslatePoint(new Point(0, 0), PageScrollViewer);
			var wantedTranslation = Math.Max(0, stickyTop - anchorPoint.Y);
			var maxTranslation = Math.Max(0, CatalogBlock.ActualHeight - FilterPanel.ActualHeight);
			FilterStickyTranslate.Y = Math.Min(wantedTranslation, maxTranslation);
		}
		catch (InvalidOperationException)
		{
			FilterStickyTranslate.Y = 0;
		}
	}

	/// <summary>
	/// WPF Border.CornerRadius does not clip child content. Keep one geometry per
	/// surface and mutate its Rect instead of allocating a new geometry on every
	/// live-resize event.
	/// </summary>
	private void RoundedClip_SizeChanged(object sender, SizeChangedEventArgs e)
	{
		var element = sender as FrameworkElement;
		if (element == null || e.NewSize.Width <= 0 || e.NewSize.Height <= 0)
			return;

		UpdateRoundedClip(element, 10.0, e.NewSize);
	}

	private static void UpdateRoundedClip(FrameworkElement element, double radius)
	{
		if (element == null || element.ActualWidth <= 0 || element.ActualHeight <= 0)
			return;

		UpdateRoundedClip(element, radius, new Size(element.ActualWidth, element.ActualHeight));
	}

	private static void UpdateRoundedClip(FrameworkElement element, double radius, Size size)
	{
		var geometry = element.Clip as RectangleGeometry;
		if (geometry == null)
		{
			geometry = new RectangleGeometry();
			geometry.RadiusX = radius;
			geometry.RadiusY = radius;
			element.Clip = geometry;
		}

		geometry.Rect = new Rect(0, 0, size.Width, size.Height);
	}

	private void SliderTimer_Tick(object sender, EventArgs e)
	{
		if (!_isActive || !IsVisible || _isFeatureStripHovered || _isTransitionRunning || _featuredItems.Count <= 1)
			return;

		AnimateToFeature((_selectedFeatureIndex + 1) % _featuredItems.Count);
	}

	private bool RefreshFeaturedItems(bool force)
	{
		var viewModel = ViewModel;
		if (!_isActive || viewModel == null)
			return false;

		var latest = viewModel.FeaturedInstances.ToArray();
		int carouselCount = Math.Max(0, latest.Length - RecommendationCount);
		var carousel = latest.Take(carouselCount).ToArray();
		var recommendations = latest.Skip(carouselCount).ToArray();

		if (!force && _featuredItems.SequenceEqual(carousel) && _recommendationItems.SequenceEqual(recommendations))
			return false;

		StopFeatureAnimations();
		_featuredItems.Clear();
		_featuredItems.AddRange(carousel);
		_recommendationItems = recommendations;

		if (_selectedFeatureIndex >= _featuredItems.Count)
			_selectedFeatureIndex = 0;

		// The last four results are reserved for the static row. Only the
		// preceding results participate in the carousel, regardless of count.
		RecommendationCards.ItemsSource = _recommendationItems;
		ApplyFeatureDataContexts();
		return true;
	}

	private void ApplyFeatureDataContexts()
	{
		if (_featuredItems.Count == 0)
		{
			HeroContentHost.DataContext = null;
			SideFeature0.DataContext = null;
			SideFeature1.DataContext = null;
			SideFeature2.DataContext = null;
			return;
		}

		HeroContentHost.DataContext = _featuredItems[_selectedFeatureIndex];

		var sideButtons = new[] { SideFeature0, SideFeature1, SideFeature2 };
		for (var i = 0; i < sideButtons.Length; i++)
		{
			if (i + 1 >= _featuredItems.Count)
			{
				sideButtons[i].DataContext = null;
				sideButtons[i].Visibility = Visibility.Collapsed;
				continue;
			}

			var sourceIndex = (_selectedFeatureIndex + i + 1) % _featuredItems.Count;
			sideButtons[i].DataContext = _featuredItems[sourceIndex];
			sideButtons[i].Visibility = Visibility.Visible;
		}
	}

	private void ClearFeatureVisuals()
	{
		if (HeroContentHost != null)
			HeroContentHost.DataContext = null;

		if (SideFeature0 != null)
			SideFeature0.DataContext = null;
		if (SideFeature1 != null)
			SideFeature1.DataContext = null;
		if (SideFeature2 != null)
			SideFeature2.DataContext = null;
		if (RecommendationCards != null)
			RecommendationCards.ItemsSource = null;
	}

	private void AnimateToFeature(int newIndex)
	{
		if (!_isActive || _featuredItems.Count == 0 ||
			newIndex < 0 || newIndex >= _featuredItems.Count)
			return;

		if (newIndex == _selectedFeatureIndex)
		{
			_lastSlideAt = DateTime.Now;
			return;
		}

		if (!AnimationPreferences.Enabled)
		{
			StopFeatureAnimations();
			_selectedFeatureIndex = newIndex;
			ApplyFeatureDataContexts();
			return;
		}

		_isTransitionRunning = true;

		var fadeOut = new DoubleAnimation
		{
			To = 0,
			Duration = TimeSpan.FromMilliseconds(150),
			EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
		};

		var slideOut = new DoubleAnimation
		{
			To = -24,
			Duration = TimeSpan.FromMilliseconds(150),
			EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
		};

		fadeOut.Completed += (s, e) =>
		{
			if (!_isActive)
			{
				_isTransitionRunning = false;
				return;
			}

			_selectedFeatureIndex = newIndex;
			ApplyFeatureDataContexts();

			HeroContentHost.Opacity = 0;
			HeroTranslate.X = 26;

			var fadeIn = new DoubleAnimation
			{
				From = 0,
				To = 1,
				Duration = TimeSpan.FromMilliseconds(240),
				EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
			};

			var slideIn = new DoubleAnimation
			{
				From = 26,
				To = 0,
				Duration = TimeSpan.FromMilliseconds(240),
				EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
			};

			fadeIn.Completed += (sender2, args2) =>
			{
				_isTransitionRunning = false;
				_lastSlideAt = DateTime.Now;
			};

			HeroContentHost.BeginAnimation(OpacityProperty, fadeIn);
			HeroTranslate.BeginAnimation(TranslateTransform.XProperty, slideIn);
			AnimateSideCards();
		};

		HeroContentHost.BeginAnimation(OpacityProperty, fadeOut);
		HeroTranslate.BeginAnimation(TranslateTransform.XProperty, slideOut);
	}

	private void StopFeatureAnimations()
	{
		_isTransitionRunning = false;

		if (HeroContentHost != null)
		{
			HeroContentHost.BeginAnimation(OpacityProperty, null);
			HeroContentHost.Opacity = 1;
		}

		if (HeroTranslate != null)
		{
			HeroTranslate.BeginAnimation(TranslateTransform.XProperty, null);
			HeroTranslate.X = 0;
		}

		var buttons = new[] { SideFeature0, SideFeature1, SideFeature2 };
		foreach (var button in buttons)
		{
			if (button == null)
				continue;

			button.BeginAnimation(OpacityProperty, null);
			button.Opacity = 1;
		}
	}

	private void AnimateSideCards()
	{
		var buttons = new[] { SideFeature0, SideFeature1, SideFeature2 };
		for (var i = 0; i < buttons.Length; i++)
		{
			var button = buttons[i];
			button.Opacity = 0.65;
			var animation = new DoubleAnimation
			{
				From = 0.65,
				To = 1,
				BeginTime = TimeSpan.FromMilliseconds(i * 35),
				Duration = TimeSpan.FromMilliseconds(180),
				EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
			};
			button.BeginAnimation(OpacityProperty, animation);
		}
	}

	private void SideFeature_Click(object sender, RoutedEventArgs e)
	{
		var button = sender as Button;
		var instance = button == null ? null : button.DataContext as InstanceModelBase;
		if (instance == null)
			return;

		var index = _featuredItems.IndexOf(instance);
		if (index >= 0)
			AnimateToFeature(index);
	}

	private void HeroCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		var viewModel = ViewModel;
		var instance = HeroContentHost.DataContext as InstanceModelBase;
		if (viewModel == null || instance == null)
			return;

		if (viewModel.Catalog.OpenInstanceProfileMenu.CanExecute(instance))
			viewModel.Catalog.OpenInstanceProfileMenu.Execute(instance);
	}

	private void RecommendationCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
	{
		var card = sender as Border;
		var instance = card?.DataContext as InstanceModelBase;
		var viewModel = ViewModel;

		if (instance == null || viewModel?.Catalog?.OpenInstanceProfileMenu == null)
			return;

		// The Update button inside the card handles its own mouse click, so this
		// bubbling handler is reached only when the user clicks the card surface.
		var command = viewModel.Catalog.OpenInstanceProfileMenu;
		if (!command.CanExecute(instance))
			return;

		command.Execute(instance);
		e.Handled = true;
	}


	private void FeatureStrip_MouseEnter(object sender, MouseEventArgs e)
	{
		_isFeatureStripHovered = true;
	}

	private void FeatureStrip_MouseLeave(object sender, MouseEventArgs e)
	{
		_isFeatureStripHovered = false;
		_lastSlideAt = DateTime.Now;
	}
}
