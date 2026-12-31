using System.Numerics;
using Content.Shared._Technovoid.Tattoo;
using Content.Shared.Humanoid;
using Robust.Client.Graphics;
using Robust.Shared.Graphics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Tattoo;

public static class TattooPainter
{
    private static readonly TextureLoadParameters Crisp = new()
    {
        Srgb = true,
        SampleParameters = new TextureSampleParameters { Filter = false },
    };

    public static TattooPlate? Paint(IClyde clyde, TattooSheet sheet, HumanoidVisualLayers layer)
    {
        if (Bounds(sheet, layer) is not { } box)
            return null;

        using var image = new Image<Rgba32>(box.Width * TattooBody.Sides, box.Height);
        for (var side = 0; side < TattooBody.Sides; side++)
        {
            if (!sheet.Faces.TryGetValue((layer, (TattooSide) side), out var face))
                continue;
            for (var y = 0; y < box.Height; y++)
            {
                for (var x = 0; x < box.Width; x++)
                {
                    var cell = face[(box.Top + y) * sheet.Grid + box.Left + x];
                    if (cell == 0)
                        continue;
                    var color = sheet.Inks[TattooSheet.InkOf(cell) - 1];
                    image[side * box.Width + x, y] = new Rgba32(color.RByte, color.GByte, color.BByte, (byte) (TattooSheet.DensityOf(cell) * byte.MaxValue));
                }
            }
        }
        return new TattooPlate(clyde.LoadTextureFromImage(image, "tattoo", Crisp), new Vector4(box.Left, box.Top, box.Width, box.Height));
    }

    public static OwnedTexture Draw(IClyde clyde, IReadOnlyList<string> rows, int width, int height)
    {
        using var image = new Image<Rgba32>(width, height);
        for (var y = 0; y < height; y++)
        {
            var row = rows[y % rows.Count];
            for (var x = 0; x < width; x++)
                image[x, y] = new Rgba32(byte.MaxValue, byte.MaxValue, byte.MaxValue, (byte) (TattooTone.Of(row[x % row.Length]) * byte.MaxValue));
        }
        return clyde.LoadTextureFromImage(image, "tattoo-art", Crisp);
    }

    private static UIBox2i? Bounds(TattooSheet sheet, HumanoidVisualLayers layer)
    {
        int left = sheet.Grid, top = sheet.Grid, right = 0, bottom = 0;
        for (var side = 0; side < TattooBody.Sides; side++)
        {
            if (!sheet.Faces.TryGetValue((layer, (TattooSide) side), out var face))
                continue;
            for (var i = 0; i < face.Length; i++)
            {
                if (face[i] == 0)
                    continue;
                left = Math.Min(left, i % sheet.Grid);
                right = Math.Max(right, i % sheet.Grid + 1);
                top = Math.Min(top, i / sheet.Grid);
                bottom = Math.Max(bottom, i / sheet.Grid + 1);
            }
        }
        return right > left ? new UIBox2i(left, top, right, bottom) : null;
    }
}
