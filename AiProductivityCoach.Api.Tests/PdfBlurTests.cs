using AiProductivityCoach.Api.AiPublishing.Pdf;
using SkiaSharp;
using Xunit;

namespace AiProductivityCoach.Api.Tests;

public class PdfBlurTests
{
    [Fact]
    public void Blurred_cover_keeps_the_ratio_and_returns_a_picture()
    {
        using var bitmap = new SKBitmap(800, 400);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            using var paint = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(0, 0, 400, 400, paint);
        }
        using var image = SKImage.FromBitmap(bitmap);
        var png = image.Encode(SKEncodedImageFormat.Png, 100).ToArray();

        var result = PdfImage.BlurredCover(png, 595.0 / 600.0);

        Assert.NotNull(result);
        using var decoded = SKBitmap.Decode(result!);
        Assert.InRange(decoded.Width / (double)decoded.Height, 0.98, 1.0);
        Assert.Null(PdfImage.BlurredCover(null, 1));
    }
}
