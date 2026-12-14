using QDeepTranslate.Native;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class GlobalHookFilterTests
{
    private const uint LlkhfInjected = 0x10;
    private const uint LlmhfInjected = 0x01;

    [Fact]
    public void AcceptsPhysicalHardwareKeyboardAndMouseInput()
    {
        Assert.True(GlobalHookService.ShouldProcessKeyboardInput(0, IntPtr.Zero));
        Assert.True(GlobalHookService.ShouldProcessMouseInput(0, IntPtr.Zero));
    }

    [Fact]
    public void AcceptsDeskflowAndRdpInjectedKeyboardAndMouseInput()
    {
        Assert.True(GlobalHookService.ShouldProcessKeyboardInput(LlkhfInjected, IntPtr.Zero));
        Assert.True(GlobalHookService.ShouldProcessKeyboardInput(LlkhfInjected, new IntPtr(0x1234)));
        Assert.True(GlobalHookService.ShouldProcessMouseInput(LlmhfInjected, IntPtr.Zero));
        Assert.True(GlobalHookService.ShouldProcessMouseInput(LlmhfInjected, new IntPtr(0x5678)));
    }

    [Fact]
    public void RejectsSelfInjectedSendInputPacketsTaggedWithOwnExtraInfo()
    {
        IntPtr ownTag = GlobalHookService.OwnInjectedInputTag;
        Assert.NotEqual(IntPtr.Zero, ownTag);

        Assert.False(GlobalHookService.ShouldProcessKeyboardInput(LlkhfInjected, ownTag));
        Assert.False(GlobalHookService.ShouldProcessKeyboardInput(0, ownTag));
        Assert.False(GlobalHookService.ShouldProcessMouseInput(LlmhfInjected, ownTag));
    }
}
