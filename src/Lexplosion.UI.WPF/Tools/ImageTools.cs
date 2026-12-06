using System;
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

using System.Windows.Media.Imaging;

namespace Lexplosion.UI.WPF.Core.Tools
{
	public static class ImageTools
	{
		private const int MaxCachedImageDimension = 256;
		private static readonly ConditionalWeakTable<byte[], BitmapImage> _decodedImages = new();
		private const string PathToDefaultImage = "pack://application:,,,/Lexplosion;component/Assets/images/icons/non_image.png";
		public static readonly BitmapImage defaultBitmapImage = LoadResourceImage(PathToDefaultImage);
		public static readonly BitmapImage defaultBitmapImageTemplate = LoadResourceImage("pack://application:,,,/Lexplosion;component/Assets/images/icons/non_image_template.png");

		private static BitmapImage LoadResourceImage(string path)
		{
			var image = new BitmapImage(new Uri(path));
			image.Freeze();
			return image;
		}

		/// <summary>
		/// Приводит массив байт в bitmapimage.
		/// </summary>
		/// <param name="bytes">Массив байт изображения</param>
		/// <returns>Итоговое изображение</returns>
		public static BitmapImage ToImage(byte[] bytes)
		{
			if (bytes == null || bytes.Length == 0)
				return defaultBitmapImage;

			if (_decodedImages.TryGetValue(bytes, out var cached))
				return cached;

			var image = ToImageWithoutValidate(bytes);
			if (image.PixelWidth > MaxCachedImageDimension || image.PixelHeight > MaxCachedImageDimension)
				return image;

			// Decode outside the table lock: a UI lookup must never wait for
			// a worker that is decoding another image.
			return _decodedImages.GetValue(bytes, _ => image);
		}

		/// <summary>
		/// Приводит массив байт в bitmapimage, не производит проверок на nullю
		/// </summary>
		/// <param name="bytes">Массив байт изображения</param>
		/// <returns>Итоговое изображение</returns>
		private static BitmapImage ToImageWithoutValidate(byte[] bytes)
		{
			try
			{
				using (var stream = new System.IO.MemoryStream(bytes))
				{
					var image = new BitmapImage();
					image.BeginInit();
					image.CacheOption = BitmapCacheOption.OnLoad;
					image.StreamSource = stream;
					image.EndInit();
					image.Freeze();
					return image;
				}
			}
			catch
			{
				return defaultBitmapImage;
			}
		}

		/// <summary>
		/// Decodes available small images on a worker before the UI binds them.
		/// Arrays are immutable snapshots; the cache does not extend their lifetime.
		/// </summary>
		public static Task PrepareImagesAsync(IEnumerable<byte[]> images, CancellationToken cancellationToken)
		{
			return Task.Run(() =>
			{
				foreach (var image in images)
				{
					cancellationToken.ThrowIfCancellationRequested();
					if (image != null && image.Length > 0)
						ToImage(image);
				}
			}, cancellationToken);
		}

		public static byte[] GenerateRandomIcon()
		{
			byte calcRes(double value)
			{
				if (value > 255) value = 255;
				else if (value < 0) value = 0;
				return (byte)value;
			}

			BitmapImage template = defaultBitmapImageTemplate;

			var colors = Lexplosion.Tools.ImageTools.GenerateColorPair();
			Color topColor = colors.Item1;
			Color bottomColor = colors.Item2;

			// Получаем размеры изображения
			int width = template.PixelWidth;
			int height = template.PixelHeight;

			// Вычисляем количество байтов на пиксель (обычно 4 для формата Pbgra32)
			int bytesPerPixel = (template.Format.BitsPerPixel + 7) / 8;
			int stride = width * bytesPerPixel;

			// Создаем массив для хранения пикселей
			byte[] templatePixels = new byte[height * stride];

			// Копируем пиксели из WriteableBitmap в массив
			template.CopyPixels(templatePixels, stride, 0);

			// Проходим по всем пикселям и заменяем цвет
			for (int i = 0; i < templatePixels.Length; i += bytesPerPixel)
			{
				byte templateB = templatePixels[i];
				byte templateG = templatePixels[i + 1];
				byte templateR = templatePixels[i + 2];
				byte templateA = templatePixels[i + 3];

				//это фон, его перерисовывать не надо
				if (templateR == 21 && templateG == 23 && templateB == 25) continue;

				Color colorToPlace;
				double blueRatio = (double)templateB / (templateG + templateR);

				//коэфициент синего больше 0.6, значит это верхняя часть картинки
				double lightnessRatio;
				if (blueRatio > 0.6)
				{
					colorToPlace = topColor;
					lightnessRatio = (templateR + templateG + templateB) / 510d;
				}
				else
				{
					lightnessRatio = (templateR + templateG + templateB) / 255d;
					colorToPlace = bottomColor;
				}

				templatePixels[i] = calcRes(colorToPlace.B * lightnessRatio);     // Синий
				templatePixels[i + 1] = calcRes(colorToPlace.G * lightnessRatio);   // Зеленый
				templatePixels[i + 2] = calcRes(colorToPlace.R * lightnessRatio);  // Красный
				templatePixels[i + 3] = templateA;  // Альфа
			}

			// Создаем новый WriteableBitmap и записываем измененные пиксели
			WriteableBitmap resultBitmap = new WriteableBitmap(width, height, template.DpiX, template.DpiY, template.Format, null);
			resultBitmap.WritePixels(new Int32Rect(0, 0, width, height), templatePixels, stride, 0);

			// Конвертируем WriteableBitmap обратно в BitmapImage
			return ConvertBitmapToByteArray(resultBitmap);
		}

		public static byte[] ConvertBitmapToByteArray(WriteableBitmap bitmap)
		{
			byte[] data;
			var encoder = new PngBitmapEncoder();
			encoder.Frames.Add(BitmapFrame.Create(bitmap));
			using (MemoryStream ms = new MemoryStream())
			{
				encoder.Save(ms);
				data = ms.ToArray();
			}

			return data;
		}
	}
}
