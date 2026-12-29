using Godot;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignMapArt
{
    private readonly MistField _mist;

    // Reuse the decoded ids before they are uploaded and discarded. A small
    // scalar field is enough for broad banks of mist (222 x 180 in the five
    // continents). Roads, labels and picking still use the exact region ids.
    private sealed class MistField
    {
        private readonly int _width, _height;
        private readonly ushort[] _ids;
        private readonly byte[] _density, _pass;
        private ImageTexture? _texture;
        private bool _active;

        // Sampling belongs to the immutable ID picture. Opacity, blur
        // passes and GPU textures must always start empty for a new run.
        internal MistField(MistField source)
        {
            (_width, _height, _ids) = (source._width, source._height, source._ids);
            _density = new byte[_ids.Length];
            _pass = new byte[_ids.Length];
        }

        internal MistField(Image ids)
        {
            const int stride = 12;
            int w = ids.GetWidth(), h = ids.GetHeight();
            _width = (w + stride - 1) / stride;
            _height = (h + stride - 1) / stride;
            _ids = new ushort[_width * _height];
            _density = new byte[_ids.Length];
            _pass = new byte[_ids.Length];
            for (int y = 0; y < _height; ++y)
            {
                int ty = (2 * y + 1) * h / (2 * _height);
                for (int x = 0; x < _width; ++x)
                {
                    int tx = (2 * x + 1) * w / (2 * _width);
                    Color id = ids.GetPixel(tx, ty);
                    _ids[y * _width + x] = (ushort)(id.R8 + 256 * id.G8);
                }
            }
        }

        internal void Refresh(float[] fog, ShaderMaterial overlay)
        {
            bool active = Array.Exists(fog, value => value > 0);
            if (active != _active)
            {
                _active = active;
                overlay.SetShaderParameter("has_mist", active);
            }
            if (!active) return;

            for (int i = 0; i < _ids.Length; i++)
            {
                int region = _ids[i] - 1;
                float amount = (uint)region < (uint)fog.Length ? fog[region] : 0f;
                _density[i] = amount > .70f ? byte.MaxValue : (byte)(amount * 140f);
            }

            // Separable five-tap filter, only when someone gains knowledge.
            Blur(_density, _pass, _width, _height, 1, _width);
            Blur(_pass, _density, _height, _width, _width, 1);
            using var image = Image.CreateFromData(_width, _height, false, Image.Format.R8, _density);
            if (_texture == null)
            {
                _texture = ImageTexture.CreateFromImage(image);
                overlay.SetShaderParameter("mist", _texture);
            }
            else _texture.Update(image);
        }

        private static void Blur(byte[] src, byte[] dst, int length, int lines, int step, int pitch)
        {
            for (int line = 0; line < lines; ++line)
            {
                int start = line * pitch, end = start + (length - 1) * step;
                for (int i = start; i <= end; i += step)
                {
                    int outer = src[Math.Max(start, i - 2 * step)] + src[Math.Min(end, i + 2 * step)];
                    int inner = src[Math.Max(start, i - step)] + src[Math.Min(end, i + step)];
                    dst[i] = (byte)((outer + 4 * inner + 6 * src[i] + 8) >> 4);
                }
            }
        }
    }
}
