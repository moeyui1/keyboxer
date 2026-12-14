using KeyBoxer.Services;
using Xunit;

namespace KeyBoxer.Tests;

public sealed class FrostedBackdropPolicyTests
{
    [Fact]
    public void CanUseDwmAcrylic_ReturnsTrueOnLocalWindows11WithTransparencyAndDwm()
    {
        var snapshot = new BackdropEnvironmentSnapshot(
            OsBuildNumber: 26300,
            IsDwmCompositionEnabled: true,
            IsSystemTransparencyEnabled: true,
            IsRemoteSession: false,
            IsRemoteControl: false);

        Assert.True(FrostedBackdropPolicy.CanUseDwmAcrylic(snapshot));
    }

    [Theory]
    [InlineData(19045, true, true, false, false)]
    [InlineData(26300, false, true, false, false)]
    [InlineData(26300, true, false, false, false)]
    [InlineData(26300, true, true, true, false)]
    [InlineData(26300, true, true, false, true)]
    public void CanUseDwmAcrylic_FallsBackWhenUnsupportedOrInRemoteDesktop(
        int osBuild,
        bool dwmEnabled,
        bool systemTransparency,
        bool remoteSession,
        bool remoteControl)
    {
        var snapshot = new BackdropEnvironmentSnapshot(
            osBuild,
            dwmEnabled,
            systemTransparency,
            remoteSession,
            remoteControl);

        Assert.False(FrostedBackdropPolicy.CanUseDwmAcrylic(snapshot));
    }
}
