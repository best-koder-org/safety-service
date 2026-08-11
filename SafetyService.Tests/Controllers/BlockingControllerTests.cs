using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using SafetyService.Controllers;
using SafetyService.DTOs;
using SafetyService.Tests.TestHelpers;
using System.Net.Http;
using System.Security.Claims;

namespace SafetyService.Tests.Controllers;

public class BlockingControllerTests : IDisposable
{
    private readonly Data.SafetyDbContext _context;
    private readonly BlockingController _controller;
    private const string TestUserId = "user-123";

    public BlockingControllerTests()
    {
        _context = TestDatabaseHelper.CreateInMemoryContext();
        var logger = Mock.Of<ILogger<BlockingController>>();
        var httpClientFactory = Mock.Of<IHttpClientFactory>();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>()).Build();
        _controller = new BlockingController(_context, logger, httpClientFactory, config);
        SetUser(_controller, TestUserId);
    }

    [Fact]
    public async Task BlockUser_ReturnsCreated_WhenValid()
    {
        var request = new BlockUserRequest
        {
            BlockedUserId = "user-456",
            Reason = "Harassment"
        };

        var result = await _controller.BlockUser(request);

        var created = Assert.IsType<CreatedAtActionResult>(result);
        Assert.Equal(201, created.StatusCode);
        var response = Assert.IsType<BlockedUserResponse>(created.Value);
        Assert.Equal("user-456", response.BlockedUserId);
    }

    [Fact]
    public async Task BlockUser_ReturnsOk_WhenAlreadyBlocked_Idempotent()
    {
        var request = new BlockUserRequest { BlockedUserId = "user-456", Reason = "Spam" };
        await _controller.BlockUser(request);

        var result = await _controller.BlockUser(request);

        Assert.IsType<OkObjectResult>(result);
    }

    [Fact]
    public async Task BlockUser_ReturnsBadRequest_WhenBlockingSelf()
    {
        var request = new BlockUserRequest { BlockedUserId = TestUserId };

        var result = await _controller.BlockUser(request);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task UnblockUser_ReturnsNoContent_WhenBlockExists()
    {
        var request = new BlockUserRequest { BlockedUserId = "user-789" };
        await _controller.BlockUser(request);

        var result = await _controller.UnblockUser("user-789");

        Assert.IsType<NoContentResult>(result);
    }

    [Fact]
    public async Task UnblockUser_ReturnsNotFound_WhenNoBlock()
    {
        var result = await _controller.UnblockUser("nobody");

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task GetBlockedUsers_ReturnsEmptyList_Initially()
    {
        var result = await _controller.GetBlockedUsers();

        var ok = Assert.IsType<OkObjectResult>(result);
        var list = Assert.IsAssignableFrom<IEnumerable<BlockedUserResponse>>(ok.Value);
        Assert.Empty(list);
    }

    [Fact]
    public async Task GetBlockedUsers_ReturnsList_AfterBlocking()
    {
        await _controller.BlockUser(new BlockUserRequest { BlockedUserId = "a" });
        await _controller.BlockUser(new BlockUserRequest { BlockedUserId = "b" });

        var result = await _controller.GetBlockedUsers();

        var ok = Assert.IsType<OkObjectResult>(result);
        var list = Assert.IsAssignableFrom<IEnumerable<BlockedUserResponse>>(ok.Value);
        Assert.Equal(2, list.Count());
    }

    [Fact]
    public async Task IsBlocked_ReturnsFalse_WhenNotBlocked()
    {
        var result = await _controller.IsBlocked("stranger");

        var ok = Assert.IsType<OkObjectResult>(result);
        var json = ok.Value!;
        var prop = json.GetType().GetProperty("isBlocked")!;
        Assert.False((bool)prop.GetValue(json)!);
    }

    [Fact]
    public async Task IsBlocked_ReturnsTrue_WhenBlocked()
    {
        await _controller.BlockUser(new BlockUserRequest { BlockedUserId = "bad-user" });

        var result = await _controller.IsBlocked("bad-user");

        var ok = Assert.IsType<OkObjectResult>(result);
        var json = ok.Value!;
        var prop = json.GetType().GetProperty("isBlocked")!;
        Assert.True((bool)prop.GetValue(json)!);
    }

    [Fact]
    public async Task MutualBlockCheck_ReturnsTrue_WhenEitherBlocked()
    {
        await _controller.BlockUser(new BlockUserRequest { BlockedUserId = "user-X" });

        var result = await _controller.MutualBlockCheck(TestUserId, "user-X");

        var ok = Assert.IsType<OkObjectResult>(result);
        var json = ok.Value!;
        var prop = json.GetType().GetProperty("isBlocked")!;
        Assert.True((bool)prop.GetValue(json)!);
    }

    [Fact]
    public async Task MutualBlockCheck_ReturnsBadRequest_WhenMissingParams()
    {
        var result = await _controller.MutualBlockCheck("", "user-X");

        Assert.IsType<BadRequestObjectResult>(result);
    }

    public void Dispose() => _context.Dispose();

    private static void SetUser(ControllerBase controller, string userId)
    {
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, userId) };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        var principal = new ClaimsPrincipal(identity);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = principal }
        };
    }
}
