using DComEasy.Core.Users;

namespace DComEasy.Core.Tests.Users;

public sealed class LocalUserPolicyTests
{
    [Theory]
    [InlineData(LocalUserState.Disabled, "user.disabled")]
    [InlineData(LocalUserState.Locked, "user.locked")]
    [InlineData(LocalUserState.Expired, "user.expired")]
    [InlineData(LocalUserState.MustChangePassword, "user.must-change-password")]
    public void Existing_unusable_account_returns_specific_stage(
        LocalUserState state,
        string expectedStage)
    {
        var decision = LocalUserPolicy.Decide(state, passwordValid: true);

        Assert.Equal(LocalUserAction.RejectState, decision.Action);
        Assert.Equal(expectedStage, decision.ErrorStage);
    }

    [Fact]
    public void Existing_user_with_wrong_password_is_rejected()
    {
        var decision = LocalUserPolicy.Decide(
            LocalUserState.Enabled,
            passwordValid: false);

        Assert.Equal(LocalUserAction.RejectPassword, decision.Action);
        Assert.Equal("user.password", decision.ErrorStage);
    }

    [Fact]
    public void Missing_user_is_created()
    {
        var decision = LocalUserPolicy.Decide(
            LocalUserState.Missing,
            passwordValid: false);

        Assert.Equal(LocalUserAction.Create, decision.Action);
    }
}
