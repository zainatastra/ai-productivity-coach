using SkiaSharp;

namespace AiProductivityCoach.Api.AiPublishing.Media
{
    /// <summary>
    /// The image AI only offers fixed shapes (landscape 3:2 at best). A profile banner must be a wide,
    /// low strip, so the generated picture is cropped around its centre to a fixed banner ratio.
    /// Cropping (instead of stretching) keeps the picture undistorted.
    /// </summary>
    public static class BannerCropper
    {
        /// <summary>Width divided by height of the finished banner (4:1, like the client's reference banners).</summary>
        public const double Ratio = 4.0;

        public static GeneratedImage ToBanner(GeneratedImage image)
        {
            try
            {
                using var source = SKBitmap.Decode(image.Bytes);
                if (source == null || source.Width < 16 || source.Height < 16) return image;

                var targetHeight = (int)Math.Round(source.Width / Ratio);
                if (targetHeight >= source.Height) return image; // already as wide as, or wider than, a banner

                // Slightly above the middle: the interesting part of a scene is rarely the very bottom.
                var top = Math.Max(0, (source.Height - targetHeight) * 2 / 5);
                var area = new SKRectI(0, top, source.Width, top + targetHeight);

                using var cropped = new SKBitmap(source.Width, targetHeight);
                if (!source.ExtractSubset(cropped, area)) return image;

                using var picture = SKImage.FromBitmap(cropped);
                using var data = picture.Encode(SKEncodedImageFormat.Jpeg, 88);
                if (data == null) return image;

                return image with { Bytes = data.ToArray(), Width = source.Width, Height = targetHeight };
            }
            catch (Exception)
            {
                return image; // never fail the banner just because the crop failed - the uncropped picture still works
            }
        }
    }
}
