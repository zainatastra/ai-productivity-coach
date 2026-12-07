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

public class PdfImageFetchTests
{
    private sealed class NoHttp : System.Net.Http.IHttpClientFactory
    {
        public System.Net.Http.HttpClient CreateClient(string name) => throw new InvalidOperationException("must not be called");
    }

    [Theory]
    [InlineData("https://127.0.0.1/a.png")]
    [InlineData("https://10.0.0.5/a.png")]
    [InlineData("https://192.168.1.2/a.png")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://[::1]/a.png")]
    public async Task Private_addresses_are_never_fetched(string url)
    {
        Assert.Null(await PdfImage.TryFetchAsync(new NoHttp(), url, null));
    }
}
