using Piston.Application.Common;

namespace Piston.Application.Tests.Common;

public class ResultTests
{
    [Fact]
    public void Success_carries_the_value()
    {
        Result<int> result = 42;

        Assert.True(result.IsSuccess);
        Assert.Null(result.Error);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public void Failure_carries_the_error_and_has_no_value()
    {
        Result<int> result = Error.NotFound("Vehicle");

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
        Assert.Equal("Vehicle was not found.", result.Error.Message);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void Non_generic_result_reports_success_and_failure()
    {
        Assert.True(Result.Success().IsSuccess);
        Assert.True(Result.Failure(Error.Forbidden()).IsFailure);
    }
}
