using System.Windows;

namespace KUID.Views
{
    public partial class GlobalSettingsWindow
    {
        private void OpenFxStudio_Click(object sender, RoutedEventArgs e)
        {
            var studio = new FxStudioWindow { Owner = this };
            studio.ShowDialog();
        }
    }
}
