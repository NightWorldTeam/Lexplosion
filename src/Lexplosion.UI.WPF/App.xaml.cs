using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;

namespace Lexplosion.UI.WPF
{
    /// <summary>
    /// Логика взаимодействия для App.xaml
    /// </summary>
    public partial class App : Application
    {
        internal static void ApplyRenderingMode(bool softwareRendering)
        {
            RenderOptions.ProcessRenderMode = softwareRendering ? RenderMode.SoftwareOnly : RenderMode.Default;
        }
    }
}
