using SkiaSharp;

namespace FinalProject.Services
{
    public sealed class SkiaImageSanitizer : IImageSanitizer
    {
        public const int MaximumFileSizeBytes = 5 * 1024 * 1024;
        public const int MaximumDimension = 4096;
        public const long MaximumPixelCount = 12_000_000;

        private const int WebpQuality = 82;

        public async Task<ImageSanitizationResult> SanitizeAsync(
            Stream source,
            long declaredLength,
            CancellationToken cancellationToken = default)
        {
            if (declaredLength <= 0)
                return new ImageSanitizationResult(ImageSanitizationStatus.Empty);

            if (declaredLength > MaximumFileSizeBytes)
                return new ImageSanitizationResult(ImageSanitizationStatus.TooLarge);

            var input = await ReadBoundedAsync(source, cancellationToken);

            if (input.Length == 0)
                return new ImageSanitizationResult(ImageSanitizationStatus.Empty);

            if (input.Length > MaximumFileSizeBytes)
                return new ImageSanitizationResult(ImageSanitizationStatus.TooLarge);

            using var encodedData = SKData.CreateCopy(input);
            using var codec = SKCodec.Create(encodedData);

            if (codec == null)
                return new ImageSanitizationResult(ImageSanitizationStatus.InvalidImage);

            if (codec.EncodedFormat is not (
                SKEncodedImageFormat.Jpeg or
                SKEncodedImageFormat.Png or
                SKEncodedImageFormat.Webp))
            {
                return new ImageSanitizationResult(
                    ImageSanitizationStatus.UnsupportedFormat);
            }

            if (!Enum.IsDefined(codec.EncodedOrigin))
                return new ImageSanitizationResult(ImageSanitizationStatus.InvalidImage);

            var imageInfo = codec.Info;

            if (imageInfo.Width <= 0 ||
                imageInfo.Height <= 0 ||
                imageInfo.Width > MaximumDimension ||
                imageInfo.Height > MaximumDimension ||
                (long)imageInfo.Width * imageInfo.Height > MaximumPixelCount)
            {
                return new ImageSanitizationResult(
                    ImageSanitizationStatus.DimensionsTooLarge);
            }

            using var bitmap = SKBitmap.Decode(codec);

            if (bitmap == null || bitmap.Width != imageInfo.Width ||
                bitmap.Height != imageInfo.Height)
            {
                return new ImageSanitizationResult(
                    ImageSanitizationStatus.InvalidImage);
            }

            using var orientedBitmap = ApplyOrientation(bitmap, codec.EncodedOrigin);
            var normalizedBitmap = orientedBitmap ?? bitmap;
            using var image = SKImage.FromBitmap(normalizedBitmap);
            using var sanitizedData = image.Encode(SKEncodedImageFormat.Webp, WebpQuality);

            if (sanitizedData == null)
                return new ImageSanitizationResult(ImageSanitizationStatus.InvalidImage);

            using var output = new MemoryStream();
            sanitizedData.SaveTo(output);

            if (output.Length == 0)
                return new ImageSanitizationResult(ImageSanitizationStatus.InvalidImage);

            if (output.Length > MaximumFileSizeBytes)
            {
                return new ImageSanitizationResult(
                    ImageSanitizationStatus.SanitizedFileTooLarge);
            }

            return new ImageSanitizationResult(
                ImageSanitizationStatus.Succeeded,
                new SanitizedImage(output.ToArray(), "image/webp"));
        }

        private static async Task<byte[]> ReadBoundedAsync(
            Stream source,
            CancellationToken cancellationToken)
        {
            await using var buffer = new MemoryStream();
            var chunk = new byte[64 * 1024];

            while (true)
            {
                var bytesRead = await source.ReadAsync(
                    chunk,
                    cancellationToken);

                if (bytesRead == 0)
                    break;

                if (buffer.Length + bytesRead > MaximumFileSizeBytes)
                    return new byte[MaximumFileSizeBytes + 1];

                await buffer.WriteAsync(
                    chunk.AsMemory(0, bytesRead),
                    cancellationToken);
            }

            return buffer.ToArray();
        }

        private static SKBitmap? ApplyOrientation(
            SKBitmap bitmap,
            SKEncodedOrigin origin)
        {
            if (origin is SKEncodedOrigin.Default or SKEncodedOrigin.TopLeft)
                return null;

            var width = bitmap.Width;
            var height = bitmap.Height;
            var swapsDimensions = origin is
                SKEncodedOrigin.LeftTop or
                SKEncodedOrigin.RightTop or
                SKEncodedOrigin.RightBottom or
                SKEncodedOrigin.LeftBottom;

            var orientedBitmap = new SKBitmap(new SKImageInfo(
                swapsDimensions ? height : width,
                swapsDimensions ? width : height));
            using var canvas = new SKCanvas(orientedBitmap);

            var matrix = origin switch
            {
                SKEncodedOrigin.TopRight =>
                    new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
                SKEncodedOrigin.BottomRight =>
                    new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
                SKEncodedOrigin.BottomLeft =>
                    new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
                SKEncodedOrigin.LeftTop =>
                    new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightTop =>
                    new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightBottom =>
                    new SKMatrix(0, -1, height, -1, 0, width, 0, 0, 1),
                SKEncodedOrigin.LeftBottom =>
                    new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
                _ => throw new InvalidDataException(
                    "The image contains an unsupported orientation.")
            };

            canvas.SetMatrix(matrix);
            canvas.DrawBitmap(
                bitmap,
                0,
                0,
                new SKSamplingOptions(SKFilterMode.Nearest),
                null);
            canvas.Flush();
            return orientedBitmap;
        }
    }
}
