using System;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using KUID.Services;

namespace KUID.Views
{
    /// <summary>
    /// Diálogo de actualizaciones. Si se le pasa un <see cref="UpdateManifest"/> ya
    /// obtenido (comprobación silenciosa en segundo plano), lo muestra directamente;
    /// si no, comprueba por su cuenta al abrirse (uso manual desde el menú de bandeja).
    /// </summary>
    public partial class UpdateWindow : Window
    {
        private UpdateManifest? _manifest;
        private CancellationTokenSource? _downloadCts;
        private bool _closed;        // la ventana ya se cerró: no se debe actuar sobre ella ni lanzar el instalador
        private bool _downloading;   // evita iniciar dos descargas a la vez

        public UpdateWindow(UpdateManifest? manifest = null)
        {
            InitializeComponent();
            _manifest = manifest;

            // Cerrar la ventana CANCELA la descarga. Antes seguía en segundo plano y, al terminar,
            // lanzaba el instalador y cerraba KUID sin que el usuario lo esperase.
            Closed += (_, _) =>
            {
                _closed = true;
                try { _downloadCts?.Cancel(); }
                catch (ObjectDisposedException) { /* ya liberado */ }
            };
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_manifest != null)
            {
                ShowAvailable(_manifest);
                return;
            }

            ShowChecking();

            try
            {
                UpdateManifest? found = await UpdateService.CheckAsync();

                if (_closed) return;   // se cerró mientras se comprobaba

                if (found != null)
                    ShowAvailable(found);
                else
                    ShowUpToDate();
            }
            catch (Exception ex)
            {
                // async void: una excepción sin capturar aquí cerraría toda la aplicación.
                Logger.Warn("Error al comprobar actualizaciones.", ex);
                if (!_closed) ShowError("No se pudo comprobar si hay actualizaciones.\n" + ex.Message);
            }
        }

        private void ShowChecking()
        {
            PanelChecking.Visibility = Visibility.Visible;
            PanelUpToDate.Visibility = Visibility.Collapsed;
            PanelAvailable.Visibility = Visibility.Collapsed;
            PanelDownloading.Visibility = Visibility.Collapsed;
            PanelError.Visibility = Visibility.Collapsed;
            BtnUpdateNow.Visibility = Visibility.Collapsed;
        }

        private void ShowUpToDate()
        {
            PanelChecking.Visibility = Visibility.Collapsed;
            PanelUpToDate.Visibility = Visibility.Visible;
            TxtCurrentVersionOk.Text = $"Versión instalada: {UpdateService.CurrentVersion}";
            BtnUpdateNow.Visibility = Visibility.Collapsed;
        }

        private void ShowAvailable(UpdateManifest manifest)
        {
            _manifest = manifest;
            PanelChecking.Visibility = Visibility.Collapsed;
            PanelAvailable.Visibility = Visibility.Visible;
            TxtVersions.Text = $"Versión instalada: {UpdateService.CurrentVersion}   →   Nueva: {manifest.Version}";
            TxtNotes.Text = string.IsNullOrWhiteSpace(manifest.Notes)
                ? "No hay notas de la versión disponibles."
                : manifest.Notes;
            BtnUpdateNow.Visibility = Visibility.Visible;
        }

        private void ShowError(string message)
        {
            PanelChecking.Visibility = Visibility.Collapsed;
            PanelAvailable.Visibility = Visibility.Collapsed;
            PanelDownloading.Visibility = Visibility.Collapsed;
            PanelError.Visibility = Visibility.Visible;
            TxtError.Text = message;
            BtnUpdateNow.Visibility = Visibility.Collapsed;
        }

        private async void BtnUpdateNow_Click(object sender, RoutedEventArgs e)
        {
            if (_manifest == null || _downloading) return;   // un solo clic = una sola descarga

            _downloading = true;
            PanelAvailable.Visibility = Visibility.Collapsed;
            PanelDownloading.Visibility = Visibility.Visible;
            BtnUpdateNow.IsEnabled = false;

            var progress = new Progress<double>(p =>
            {
                ProgressDownload.Value = p;
                TxtProgressPercent.Text = $"{p:0}%";
            });

            _downloadCts = new CancellationTokenSource();

            try
            {
                string installerPath = await UpdateService.DownloadAsync(_manifest, progress, _downloadCts.Token);

                if (_closed)
                {
                    Logger.Info("Actualización descargada pero la ventana se cerró: no se lanza el instalador.");
                    return;
                }

                UpdateService.LaunchInstallerAndExit(installerPath);
            }
            catch (OperationCanceledException)
            {
                Logger.Info("Descarga de la actualización cancelada.");
            }
            catch (Exception ex)
            {
                Logger.Error("Error descargando la actualización.", ex);
                if (!_closed) ShowError("No se pudo descargar la actualización.\n" + ex.Message);
            }
            finally
            {
                _downloading = false;
                if (!_closed) BtnUpdateNow.IsEnabled = true;
            }
        }

        private void BtnLater_Click(object sender, RoutedEventArgs e) => Close();
        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
                DragMove();
        }
    }
}
