using DComEasy.Core.Common;

namespace DComEasy.Core.Tests.Common;

public sealed class OperationResultTests
{
    [Fact]
    public void Success_contains_value_and_no_error()
    {
        var result = OperationResult<int>.Success(7);

        Assert.True(result.IsSuccess);
        Assert.Equal(7, result.Value);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Failure_contains_stage_code_and_confidence()
    {
        var error = new OperationError(
            "user.password",
            "1326",
            "密码错误",
            ErrorConfidence.Confirmed);

        var result = OperationResult<string>.Failure(error);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(error, result.Error);
    }
}
