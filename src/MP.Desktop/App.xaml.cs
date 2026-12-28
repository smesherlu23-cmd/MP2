global using System.IO;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using MP.Domain;
global using MP.Engine;
global using MP.Infrastructure;
global using MP.Application;
global using static MP.Desktop.Widgets;
using System.Windows.Media.Imaging;

namespace MP.Desktop;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Theme.Initialize(Resources);
        bool test = e.Args is ["--check", _];
        string folder = test ? Path.GetFullPath(e.Args[1]) :
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MP");
        Directory.CreateDirectory(folder);
        if (test && Directory.EnumerateFileSystemEntries(folder).Any())
        {
            Shutdown(2);
            return;
        }
        try
        {
            // Не допускаем одновременной записи одного черновика двумя окнами.
            if (!test)
            {
                try { sessionLock = File.Open(Path.Combine(folder, "session.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException ex) when ((ex.HResult & 0xFFFF) == 32)
                {
                    MessageBox.Show("Этот проект уже открыт в другом окне.", "MP");
                    Shutdown(1);
                    return;
                }
            }
            var window = new MainWindow(folder);
            if (!test) { window.Show(); return; }
            window.SmokeTest(folder);
            File.WriteAllText(Path.Combine(folder, "ok.txt"), "MP " + typeof(App).Assembly.GetName().Version!.ToString(3) + " · Engine " + Battle.Version);
            Shutdown(0);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(folder,"error.log"), ex.ToString());
            if (!test) MessageBox.Show(ex.GetBaseException().Message, "MP · Ошибка открытия проекта");
            Shutdown(1);
        }
    }

    private FileStream? sessionLock;

    protected override void OnExit(ExitEventArgs e)
    {
        sessionLock?.Dispose();
        base.OnExit(e);
    }

    internal static void Render(FrameworkElement element, string path, int width=1340, int height=870)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0,0,width,height));
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path);
        encoder.Save(output);
    }
}
