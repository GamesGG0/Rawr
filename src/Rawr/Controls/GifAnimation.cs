using System.Drawing.Imaging;
using System.IO;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Rawr.Controls;

public static class GifAnimation
{
    private const int FrameDelayPropertyId = 0x5100;

    public static void Play(Image target, Stream gif)
    {
        var (frames, delays) = Decode(gif);
        if (frames.Count == 0) return;

        target.Source = frames[0];
        if (frames.Count == 1) return;

        var animation = new ObjectAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        var time = TimeSpan.Zero;
        for (var i = 0; i < frames.Count; i++)
        {
            animation.KeyFrames.Add(new DiscreteObjectKeyFrame(frames[i], KeyTime.FromTimeSpan(time)));
            time += delays[i];
        }

        animation.Duration = time;
        target.BeginAnimation(Image.SourceProperty, animation);
    }

    private static (List<BitmapSource> Frames, List<TimeSpan> Delays) Decode(Stream gif)
    {
        var frames = new List<BitmapSource>();
        var delays = new List<TimeSpan>();

        using var buffer = new MemoryStream();
        gif.CopyTo(buffer);
        buffer.Position = 0;

        using var image = System.Drawing.Image.FromStream(buffer);
        var dimension = new FrameDimension(image.FrameDimensionsList[0]);
        var count = image.GetFrameCount(dimension);
        var delayBytes = image.PropertyIdList.Contains(FrameDelayPropertyId) ? image.GetPropertyItem(FrameDelayPropertyId)?.Value : null;

        for (var i = 0; i < count; i++)
        {
            image.SelectActiveFrame(dimension, i);
            using var bitmap = new System.Drawing.Bitmap(image.Width, image.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
            {
                graphics.DrawImage(image, 0, 0, image.Width, image.Height);
            }

            var data = bitmap.LockBits(new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                var frame = BitmapSource.Create(bitmap.Width, bitmap.Height, 96, 96, PixelFormats.Bgra32, null,
                    data.Scan0, data.Stride * bitmap.Height, data.Stride);
                frame.Freeze();
                frames.Add(frame);
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            var centiseconds = delayBytes is not null && delayBytes.Length >= (i + 1) * 4 ? BitConverter.ToInt32(delayBytes, i * 4) : 10;
            if (centiseconds <= 1) centiseconds = 10;
            delays.Add(TimeSpan.FromMilliseconds(centiseconds * 10));
        }

        return (frames, delays);
    }
}
