using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KUID.Views;
using Xunit;

namespace KUID.Tests
{
    public class RenderSnapshotTest
    {
        [Fact]
        public void RenderSettingsWindowSnapshot()
        {
            var thread = new Thread(() =>
            {
                if (Application.Current == null)
                {
                    _ = new Application();
                }

                var win = new GlobalSettingsWindow();
                var content = (UIElement)win.Content;
                content.Measure(new Size(960, 680));
                content.Arrange(new Rect(0, 0, 960, 680));
                content.UpdateLayout();

                var rtb = new RenderTargetBitmap(960, 680, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(content);

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(rtb));

                string outputDirectory = Path.Combine(Path.GetTempPath(), "KUID.Tests", "RenderSnapshot");
                Directory.CreateDirectory(outputDirectory);
                string outPath = Path.Combine(outputDirectory, "current_render.png");
                using (var fs = File.Create(outPath))
                {
                    encoder.Save(fs);
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }
    }
}
