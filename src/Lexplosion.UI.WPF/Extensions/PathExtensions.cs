using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Lexplosion.UI.WPF.Extensions
{
    public static class PathExtensions
    {
        private const int GeometryCacheCapacity = 256;
        private static readonly Dictionary<string, Geometry> _geometryCache = new();
        private static readonly object _geometryCacheLock = new();

        /// <summary>
        /// Shares immutable icon geometry by path data. The bounded cache does not retain controls.
        /// </summary>
        public static Geometry GetIconGeometry(string data)
        {
            if (string.IsNullOrEmpty(data))
                return Geometry.Empty;

            lock (_geometryCacheLock)
            {
                if (_geometryCache.TryGetValue(data, out var cached))
                    return cached;

                var geometry = Geometry.Parse(data);
                if (!geometry.CanFreeze)
                    return geometry;

                geometry.Freeze();
                if (_geometryCache.Count < GeometryCacheCapacity)
                    _geometryCache.Add(data, geometry);

                return geometry;
            }
        }

        #region String Data Property


        public static DependencyProperty StringDataProperty
            = DependencyProperty.RegisterAttached("StringData", typeof(string), typeof(PathExtensions),
                new PropertyMetadata(string.Empty, OnStringDataChanged));

        private static void OnStringDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is System.Windows.Shapes.Path)
            {
                var path = d as System.Windows.Shapes.Path;
                if (path.Data == e.OldValue)
                    return;
                path.Data = GetIconGeometry(e.NewValue?.ToString());
            }
        }

        public static void SetStringData(DependencyObject dp, string value)
        {
            dp?.SetValue(StringDataProperty, value);
        }

        public static string GetStringData(DependencyObject dp)
        {
            return (string)dp?.GetValue(StringDataProperty);
        }


        #endregion String Data Property


        #region String Key Data Property


        public static DependencyProperty StringKeyDataProperty
            = DependencyProperty.RegisterAttached("StringKeyData", typeof(string), typeof(PathExtensions),
                new FrameworkPropertyMetadata(string.Empty, OnStringKeyDataChanged));

        private static void OnStringKeyDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is System.Windows.Shapes.Path && e.NewValue is string)
            {
                //Runtime.DebugWrite(e.NewValue);
                var path = d as System.Windows.Shapes.Path;
                // для всех икнок в этом проекте, ключём является PD (PathData) + название иконки,
                // создано для избежание колизий, с текстами локализации.
                path.Data = GetIconGeometry((string)App.Current.Resources["PD" + e.NewValue]);
            }
        }

        public static void SetStringKeyData(DependencyObject dp, string value)
        {
            dp?.SetValue(StringKeyDataProperty, value);
        }

        public static string GetStringKeyData(DependencyObject dp)
        {
            return (string)dp?.GetValue(StringKeyDataProperty);
        }


        #endregion String Key Data Property
    }
}
