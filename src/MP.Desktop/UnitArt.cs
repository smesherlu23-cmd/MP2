using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MP.Desktop;

internal static partial class Widgets
{
    // Атлас загружаем один раз. В карточках используются те же четыре фрагмента,
    // собственные фото участника и комплекта имеют приоритет.
    private static readonly Lazy<BitmapSource[]> portraits = new(() =>
    {
        var source = new BitmapImage(new Uri("pack://application:,,,/UnitAtlas.png"));
        BitmapSource Crop(int x, int y, int width, int height)
        {
            var portrait = new CroppedBitmap(source, new Int32Rect(x,y,width,height));
            portrait.Freeze();
            return portrait;
        }
        return [Crop(0,0,627,630), Crop(627,0,627,630), Crop(0,630,610,624), Crop(610,630,644,624)];
    });

    internal static string? ChoosePicture(Window owner)
    {
        var dialog = new OpenFileDialog { Filter = "Изображение|*.png;*.jpg;*.jpeg", Title = "Фото образца" };
        if (dialog.ShowDialog(owner)!=true) return null;
        if (new FileInfo(dialog.FileName).Length > 16 * 1024 * 1024)
            throw new ArgumentException("Размер исходного фото не должен превышать 16 МБ.");
        using var source = File.OpenRead(dialog.FileName);
        var decoder = BitmapDecoder.Create(source, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var frame = decoder.Frames[0];
        if ((long)frame.PixelWidth * frame.PixelHeight > 40_000_000)
            throw new ArgumentException("Выберите изображение до 40 мегапикселей.");
        double scale = Math.Min(1, 960d / Math.Max(frame.PixelWidth, frame.PixelHeight));
        BitmapSource normalized = scale == 1 ? frame : new TransformedBitmap(frame, new ScaleTransform(scale, scale));
        using var buffer = new MemoryStream();
        BitmapEncoder encoder = decoder is PngBitmapDecoder ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 88 };
        encoder.Frames.Add(BitmapFrame.Create(normalized));
        encoder.Save(buffer);
        string mime = encoder is PngBitmapEncoder ? "png" : "jpeg";
        return $"data:image/{mime};base64,{Convert.ToBase64String(buffer.ToArray())}";
    }

    internal static FrameworkElement UnitArt(Model model, Gear? gear, double height)
    {
        int position = model.Kind==Kind.Vehicle ? 3 :
            model.Service is Service.Medic or Service.Evacuation ? 2 : model.Officer ? 1 : 0;
        var picture = (BitmapSource?)Editor.Decode(model.Picture) ?? Editor.Decode(gear?.Picture) ?? portraits.Value[position];
        var image = new Image { Height=height, Source=picture, Stretch=Stretch.Uniform,
            VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        System.Windows.Automation.AutomationProperties.SetName(image,model.Id);
        return image;
    }
}
