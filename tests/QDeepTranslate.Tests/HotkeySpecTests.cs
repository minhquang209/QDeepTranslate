using QDeepTranslate.Models;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class HotkeySpecTests
{
    [Fact]
    public void ParsesDoubleTapCtrlCC()
    {
        bool ok = HotkeySpec.TryParse("Ctrl+C+C", out var spec);
        Assert.True(ok);
        Assert.True(spec.Ctrl);
        Assert.False(spec.Alt);
        Assert.False(spec.Shift);
        Assert.True(spec.IsDoubleTap);
        Assert.Equal('C', spec.VirtualKeyCode);
        Assert.Equal("Ctrl+C+C", spec.ToString());
    }

    [Theory]
    [InlineData("Ctrl+Q", true, false, false, 'Q', false)]
    [InlineData("Ctrl+Shift+Q", true, false, true, 'Q', false)]
    [InlineData("Alt+Q", false, true, false, 'Q', false)]
    [InlineData("Alt+W", false, true, false, 'W', false)]
    public void ParsesStandardHotkeys(string input, bool ctrl, bool alt, bool shift, int vk, bool isDouble)
    {
        bool ok = HotkeySpec.TryParse(input, out var spec);
        Assert.True(ok);
        Assert.Equal(ctrl, spec.Ctrl);
        Assert.Equal(alt, spec.Alt);
        Assert.Equal(shift, spec.Shift);
        Assert.Equal(vk, spec.VirtualKeyCode);
        Assert.Equal(isDouble, spec.IsDoubleTap);
        Assert.Equal(input, spec.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+C+V")]
    [InlineData("InvalidKey123")]
    public void RejectsInvalidHotkeys(string input)
    {
        Assert.False(HotkeySpec.TryParse(input, out _));
    }
}
