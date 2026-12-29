using System.Buffers.Binary;
using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignMapArt
{
    // A single trip out of hero setup. Only CPU pixels can cross the scene
    // boundary. Find still chooses the map and builds every world-specific layer.
    internal sealed class PreparedMap(ContentDatabase content, ulong seed, ContentId scenario) : IDisposable
    {
        private sealed record Page(string Path, byte[] Encoded, Task<Image?> Pixels);
        // On a small or unknown memory budget retain the previous two-page limit.
        // The third map can occupy a further 16.5 MiB before the scene changes.
        private readonly int _limit = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >= (4L << 30) ? 3 : 2;
        private readonly List<Page> _pages = new(3);
        private int _next;

        internal bool Matches(CampaignRun run) => ReferenceEquals(content, run.Content)
            && seed == run.World.Seed && scenario.Value == run.ScenarioKey;

        internal bool Pending => _next < _limit && (_pages.Count == 0 || _pages[^1].Pixels.IsCompleted);

        // One kept PNG per idle frame. Do not contend with the preview or
        // launch concurrent decoders. A quick departure never waits for a decoder.
        internal void PrepareNext()
        {
            // Keep the ID mask last. It is needed only after the map is
            // confirmed and the preview has finished both larger decodes.
            int page = _next++;
            bool picture = page == 0;
            string path = Root + scenario.Name + (page switch
            {
                0 => ".png",
                1 => "_data.png",
                _ => "_ids.png",
            });
            if (!Godot.FileAccess.FileExists(path)) return;
            using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
            const int maxEncoded = 4 * 1024 * 1024;
            if (file == null) return;
            var length = file.GetLength();
            if (length is < 33 or > maxEncoded) return;
            byte[] bytes = file.GetBuffer((long)length);
            if (bytes.Length != (int)length || BinaryPrimitives.ReadUInt64BigEndian(bytes) != 0x89504E470D0A1A0AUL
                || !bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8) || bytes[24] != 8 || bytes[25] != 2) return;
            uint width = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16));
            uint height = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20));
            if (width is 0 or > 4096 || height is 0 or > 4096 || width * height > 5_760_000) return;
            _pages.Add(new(path, bytes, Task.Run(() => Decode(bytes, picture))));
        }

        // This unshared CPU Image is owned by the worker until task completion.
        // No scene, resource cache, file handle or RenderingServer access here.
        private static Image? Decode(byte[] bytes, bool picture)
        {
            Image? image = new Image();
            try
            {
                if (image.LoadPngFromBuffer(bytes) == Error.Ok && image.GetFormat() == Image.Format.Rgb8
                    && (!picture || image.GenerateMipmaps() == Error.Ok))
                {
                    var ready = image;
                    image = null;
                    return ready;
                }
                return null;
            }
            finally
            {
                image?.Dispose();
            }
        }

        internal bool CopyTo(string path, byte[] bytes, Image target)
        {
            for (int i = 0; i < _pages.Count; i++)
            {
                var page = _pages[i];
                if (path != page.Path || !page.Pixels.IsCompletedSuccessfully
                    || !bytes.AsSpan().SequenceEqual(page.Encoded) || page.Pixels.Result is not { } pixels) continue;
                _pages.RemoveAt(i);
                using (pixels) target.CopyFrom(pixels);
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            foreach (var page in _pages)
            {
                if (page.Pixels.IsCompleted) Release(page.Pixels);
                else _ = page.Pixels.ContinueWith(Release, TaskScheduler.Default);
            }
            _pages.Clear();
            _next = _limit;
        }

        private static void Release(Task<Image?> task)
        {
            if (task.IsCompletedSuccessfully) task.Result?.Dispose();
            else _ = task.Exception;
        }
    }
}
