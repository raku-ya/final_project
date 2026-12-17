using FinalProject.Api.Controllers;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace FinalProject.Tests.Controllers;

public class AccountsControllerTests
{
    [Fact]
    public void Test_ReturnsOkWithExpectedPayload()
    {
        var controller = new AccountsController();

        var result = controller.Test();

        var okResult = Assert.IsType<OkObjectResult>(result);
        Assert.NotNull(okResult.Value);
        var value = okResult.Value!;

        var type = value.GetType();
        Assert.Equal("API is working!", type.GetProperty("message")?.GetValue(value));
        Assert.Equal(true, type.GetProperty("success")?.GetValue(value));
    }
}