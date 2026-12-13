using System.IO;
using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class TrayIconFactoryTests
{
    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    [InlineData(64)]
    [InlineData(256)]
    public void CreateIconBitmap_ProducesVisibleKeyboardPixelsAtEverySize(int size)
    {
        using var bitmap = TrayIconFactory.CreateIconBitmap(size);

        Assert.Equal(size, bitmap.Width);
        Assert.Equal(size, bitmap.Height);

        var opaquePixels = 0;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (bitmap.GetPixel(x, y).A > 0)
                {
                    opaquePixels++;
                }
            }
        }

        Assert.True(opaquePixels > size * size * 0.4, $"Expected icon to occupy substantial area at {size}px");
    }

    [Fact]
    public void BuildMultiSizeIcoBytes_EmitsValidSevenFrameWin32Icon()
    {
        var bytes = TrayIconFactory.BuildMultiSizeIcoBytes();

        Assert.True(bytes.Length > 1000);
        using var stream = new MemoryStream(bytes);
        using var reader = new BinaryReader(stream);
        Assert.Equal((ushort)0, reader.ReadUInt16());
        Assert.Equal((ushort)1, reader.ReadUInt16());
        Assert.Equal((ushort)7, reader.ReadUInt16());
    }
}
