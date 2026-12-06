using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using Lexplosion.Global;
using Lexplosion.Tools;

namespace Lexplosion.Logic
{
	[Serializable]
	public class Settings
	{
        public event Action<string> ValueChanged;

        private string _javaPath = null;
		public string JavaPath
		{
			get
			{
				return (IsCustomJava == true) ? _javaPath : "";
			}
			set
			{
				_javaPath = value;
			}
		}

		private string _java17Path = null;
		public string Java17Path
		{
			get
			{
				return (IsCustomJava17 == true) ? _java17Path : "";
			}
			set
			{
				_java17Path = value;
			}
		}

        public bool? IsCustomJava = null;
        public bool? IsCustomJava17 = null;
        public string GamePath = null;
        public uint? Xmx = null;
        public uint? Xms = null;
        public uint? WindowWidth = null;
        public uint? WindowHeight = null;
        public bool? IsShowConsole = null;
        public bool? IsHiddenMode = null;
        public bool? IsAutoUpdate = null;
        public bool? NwClientByDefault = null;
        public string GameArgs = null;
        /// <summary>
        /// Использовать ли в приоритете в сетевой игре прямое подключение.
        /// </summary>
        public bool NetworkDirectConnection = true;
        public string LanguageId = string.Empty;
        public string AccentColor = string.Empty;
        [OptionalField]
        public string[] CustomAccentColors;
        [OptionalField]
        public Dictionary<string, string> CustomThemeAccentColors;
        [OptionalField]
        public string[] FavoriteThemeNames;
        [OptionalField]
        public string[] AuthoredThemeFileNames;
        [OptionalField]
        public string[] FavoriteInstanceIds;
        [OptionalField]
        public string[] FavoriteInstanceOrder;
        public string ThemeName = string.Empty;
        public string AppHeaderTemplateName = string.Empty;
		public bool DisplayPremiumBanner = true;
        /// <summary>
        /// Адрес сервера для автовхода при запуске майкрафта.
        /// Параметр только для настроек конкретного клиента. 
        /// </summary>
        public string AutoLoginServer = null;

		/// <summary>
		/// Указывает новый ли это интерфейс. null или false - старый. В новом ставится true
		/// </summary>
		public bool? ItIsNotShit = null;

		/// <summary>
		/// Использовать систему скинов NightWorld
		/// </summary>
		public bool? IsNightWorldSkinSystem = null;

		/// <summary>
		/// Аргументы JVM
		/// </summary>
		public string JVMArgs = null;

		public bool NavBarInLeft = true;
		public bool IsPortableMode = false;

        /// <summary>
        /// Центрирование окна на экране после масштабирования.
        /// </summary>
        public bool IsCenterWindowAuto = true;
        /// <summary>
        /// Выполняет слияние с другим экземпляром настроек.
        /// Если режим приоритетный, то в данном экземпляре будут заменены только пустые поля на поля из settings,
        /// Если режим не приоритетный, то в даном экземпляре будут заменены все поля, которые в settings не пустые.
        /// Уровень масштабирования интерфейса.
        /// </summary>
		private double _zoomLevel;
        public double ZoomLevel
        {
            get => _zoomLevel; set
            {
                _zoomLevel = value;
                ValueChanged?.Invoke(nameof(ZoomLevel));
            }
        }
        /// <summary>
        /// Статус значения отвечающего работу анимаций в момент изменения масштабирования.
        /// </summary>
        public bool IsScalingAnimationEnabled;

        /// <summary>
        /// Выполняет слияние с другим экземпляром настроек.
        /// Если режим приоритетный, то в данном экземпляре будут заменены только пустые поля на поля из settings,
        /// Если режим не приоритетный, то в даном экземпляре будут заменены все поля, которые в settings не пустые.
        /// </summary>
        /// <param name="settings">Экземпляр, с которым нужно выполнить слияние</param>
        /// <param name="priority">Приоритетный ли режим</param>
        public void Merge(Settings settings, bool priority = false)
		{
			if (priority)
			{
				if (string.IsNullOrWhiteSpace(JavaPath)) JavaPath = settings.JavaPath;
				if (string.IsNullOrWhiteSpace(Java17Path)) Java17Path = settings.Java17Path;
				if (IsCustomJava == null) IsCustomJava = settings.IsCustomJava;
				if (IsCustomJava17 == null) IsCustomJava17 = settings.IsCustomJava17;
				if (GamePath == null) GamePath = settings.GamePath;
				if (Xmx == null) Xmx = settings.Xmx;
				if (Xms == null) Xms = settings.Xms;
				if (WindowWidth == null) WindowWidth = settings.WindowWidth;
				if (WindowHeight == null) WindowHeight = settings.WindowHeight;
				if (IsShowConsole == null) IsShowConsole = settings.IsShowConsole;
				if (IsHiddenMode == null) IsHiddenMode = settings.IsHiddenMode;
				if (IsAutoUpdate == null) IsAutoUpdate = settings.IsAutoUpdate;
				if (NwClientByDefault == null) NwClientByDefault = settings.NwClientByDefault;
				if (IsNightWorldSkinSystem == null) IsNightWorldSkinSystem = settings.IsNightWorldSkinSystem;
				if (GameArgs == null) GameArgs = settings.GameArgs;
				if (JVMArgs == null) JVMArgs = settings.JVMArgs;
				if (string.IsNullOrWhiteSpace(AutoLoginServer)) AutoLoginServer = settings.AutoLoginServer;
                if (string.IsNullOrWhiteSpace(LanguageId)) LanguageId = settings.LanguageId;
                if (string.IsNullOrWhiteSpace(ThemeName)) ThemeName = settings.ThemeName;
                if (string.IsNullOrWhiteSpace(AccentColor)) AccentColor = settings.AccentColor;
                if (CustomAccentColors == null) CustomAccentColors = settings.CustomAccentColors;
                if (CustomThemeAccentColors == null) CustomThemeAccentColors = settings.CustomThemeAccentColors;
                if (FavoriteThemeNames == null) FavoriteThemeNames = settings.FavoriteThemeNames;
                if (AuthoredThemeFileNames == null) AuthoredThemeFileNames = settings.AuthoredThemeFileNames;
                if (string.IsNullOrWhiteSpace(AppHeaderTemplateName)) AppHeaderTemplateName = settings.AppHeaderTemplateName;
                if (ZoomLevel == 1) ZoomLevel = settings.ZoomLevel;
            }
            else
            {
                if (settings.JavaPath != null) JavaPath = settings.JavaPath;
                if (settings.Java17Path != null) Java17Path = settings.Java17Path;
                if (settings.IsCustomJava != null) IsCustomJava = settings.IsCustomJava;
                if (settings.IsCustomJava17 != null) IsCustomJava17 = settings.IsCustomJava17;
                if (settings.GamePath != null) GamePath = settings.GamePath;
                if (settings.Xmx != null) Xmx = settings.Xmx;
                if (settings.Xms != null) Xms = settings.Xms;
                if (settings.WindowWidth != null) WindowWidth = settings.WindowWidth;
                if (settings.WindowHeight != null) WindowHeight = settings.WindowHeight;
                if (settings.IsShowConsole != null) IsShowConsole = settings.IsShowConsole;
                if (settings.IsHiddenMode != null) IsHiddenMode = settings.IsHiddenMode;
                if (settings.IsAutoUpdate != null) IsAutoUpdate = settings.IsAutoUpdate;
				if (settings.IsNightWorldSkinSystem != null) IsNightWorldSkinSystem = settings.IsNightWorldSkinSystem;
				if (settings.GameArgs != null) GameArgs = settings.GameArgs;
				if (settings.JVMArgs != null) JVMArgs = settings.JVMArgs;
				if (!string.IsNullOrWhiteSpace(settings.LanguageId)) LanguageId = settings.LanguageId;
                if (!string.IsNullOrWhiteSpace(settings.ThemeName)) ThemeName = settings.ThemeName;
                if (!string.IsNullOrWhiteSpace(settings.AccentColor)) AccentColor = settings.AccentColor;
                if (settings.CustomAccentColors != null) CustomAccentColors = settings.CustomAccentColors;
                if (settings.CustomThemeAccentColors != null) CustomThemeAccentColors = settings.CustomThemeAccentColors;
                if (settings.FavoriteThemeNames != null) FavoriteThemeNames = settings.FavoriteThemeNames;
                if (settings.AuthoredThemeFileNames != null) AuthoredThemeFileNames = settings.AuthoredThemeFileNames;
                if (settings.FavoriteInstanceIds != null) FavoriteInstanceIds = settings.FavoriteInstanceIds;
                if (settings.FavoriteInstanceOrder != null) FavoriteInstanceOrder = settings.FavoriteInstanceOrder;
                if (!string.IsNullOrWhiteSpace(settings.AppHeaderTemplateName)) AppHeaderTemplateName = settings.AppHeaderTemplateName;
                if (settings.ZoomLevel > 0) ZoomLevel = settings.ZoomLevel;
                AutoLoginServer = settings.AutoLoginServer;
            }

			NetworkDirectConnection = settings.NetworkDirectConnection;
			ItIsNotShit = settings.ItIsNotShit;
			NavBarInLeft = settings.NavBarInLeft;
			NwClientByDefault = settings.NwClientByDefault;
			IsScalingAnimationEnabled = settings.IsScalingAnimationEnabled;
			DisplayPremiumBanner = settings.DisplayPremiumBanner;
		}

        /// <summary>
        /// Returns a saved accent override for a custom theme, or null for its original accent.
        /// </summary>
        public string GetCustomThemeAccentColor(string themeName)
        {
            if (string.IsNullOrWhiteSpace(themeName) || CustomThemeAccentColors == null)
                return null;

            foreach (var entry in CustomThemeAccentColors)
            {
                if (string.Equals(entry.Key, themeName, StringComparison.OrdinalIgnoreCase))
                    return entry.Value;
            }

            return null;
        }

        /// <summary>
        /// Saves an accent independently of the built-in theme accent. Null removes the override.
        /// Existing settings may use a case-sensitive dictionary, so match names explicitly.
        /// </summary>
        public bool SetCustomThemeAccentColor(string themeName, string color)
        {
            if (string.IsNullOrWhiteSpace(themeName) || GetCustomThemeAccentColor(themeName) == color)
                return false;

            CustomThemeAccentColors ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var keys = CustomThemeAccentColors.Keys.Where(key => string.Equals(key, themeName, StringComparison.OrdinalIgnoreCase)).ToArray();

            foreach (var key in keys)
            {
                CustomThemeAccentColors.Remove(key);
            }

            if (color != null)
                CustomThemeAccentColors[themeName] = color;

            return true;
        }

        /// <summary>
        /// Checks whether a user theme is pinned to the quick selector.
        /// Theme names are unique and compared case-insensitively.
        /// </summary>
        public bool IsFavoriteTheme(string themeName)
        {
            return !string.IsNullOrWhiteSpace(themeName) && (FavoriteThemeNames?.Contains(themeName, StringComparer.OrdinalIgnoreCase) ?? false);
        }

        /// <summary>
        /// Updates the persisted favorite names without introducing duplicates.
        /// </summary>
        public bool SetFavoriteTheme(string themeName, bool favorite)
        {
            if (string.IsNullOrWhiteSpace(themeName) || IsFavoriteTheme(themeName) == favorite)
                return false;

            var names = FavoriteThemeNames ?? Array.Empty<string>();
            FavoriteThemeNames = favorite
                ? names.Concat(new[] { themeName }).ToArray()
                : names.Where(name => !string.Equals(name, themeName, StringComparison.OrdinalIgnoreCase)).ToArray();

            return true;
        }

        /// <summary>
        /// Identifies a theme created on this installation by its stable managed filename.
        /// </summary>
        public bool IsAuthoredTheme(string fileName)
        {
            return !string.IsNullOrWhiteSpace(fileName) && (AuthoredThemeFileNames?.Contains(fileName, StringComparer.OrdinalIgnoreCase) ?? false);
        }

        /// <summary>
        /// Stores local authorship separately from the portable theme definition.
        /// </summary>
        public bool SetAuthoredTheme(string fileName, bool authored)
        {
            if (string.IsNullOrWhiteSpace(fileName) || IsAuthoredTheme(fileName) == authored)
                return false;

            var names = AuthoredThemeFileNames ?? Array.Empty<string>();
            AuthoredThemeFileNames = authored
                ? names.Concat(new[] { fileName }).ToArray()
                : names.Where(name => !string.Equals(name, fileName, StringComparison.OrdinalIgnoreCase)).ToArray();

            return true;
        }

        /// <summary>
        /// Checks a locally stored favorite by its stable instance identifier.
        /// </summary>
        public bool IsFavoriteInstance(string localId)
        {
            return !string.IsNullOrEmpty(localId) && (FavoriteInstanceIds?.Contains(localId, StringComparer.Ordinal) ?? false);
        }

        /// <summary>
        /// Changes favorite membership, keeping the most recently added item first.
        /// </summary>
        public bool SetFavoriteInstance(string localId, bool favorite)
        {
            if (string.IsNullOrEmpty(localId) || IsFavoriteInstance(localId) == favorite)
                return false;

            var ids = FavoriteInstanceIds ?? Array.Empty<string>();
            FavoriteInstanceIds = favorite
                ? new[] { localId }.Concat(ids).ToArray()
                : ids.Where(id => !string.Equals(id, localId, StringComparison.Ordinal)).ToArray();

            return true;
        }

		public Settings Copy()
		{
			using (MemoryStream ms = new MemoryStream())
			{
				BinaryFormatter formatter = new BinaryFormatter();
				formatter.Serialize(ms, this);
				ms.Position = 0;
				return (Settings)formatter.Deserialize(ms);
			}
		}

		public static Settings GetDefault()
		{
			uint xmx = Environment.Is64BitOperatingSystem ? (uint)(NativeMethods.GetRamCount() / 2) : (uint)1024;
			if (xmx > 8192) xmx = 8192;
			if (xmx < 1024) xmx = 1024;

			return new Settings
			{
				JavaPath = "",
				Java17Path = "",
				IsCustomJava = false,
				IsCustomJava17 = false,
				GamePath = LaunсherSettings.gamePath,
				Xmx = xmx,
				Xms = 256,
				WindowWidth = 854,
				WindowHeight = 480,
				IsShowConsole = false,
				IsHiddenMode = false,
				GameArgs = "",
				JVMArgs = "",
				IsAutoUpdate = false,
				NetworkDirectConnection = true,
				NwClientByDefault = null,
				LanguageId = "ru-RU",
				ThemeName = "DarkColorTheme",
				AccentColor = "#167ffc",
				ItIsNotShit = true,
				NavBarInLeft = true,
				IsPortableMode = false,
                IsNightWorldSkinSystem = true,
                AppHeaderTemplateName = "MacOS",
                ZoomLevel = 1,
                IsCenterWindowAuto = true,
                IsScalingAnimationEnabled = true,
                DisplayPremiumBanner = true,
            };
        }
    }
}
