using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using SafetyService.Controllers;
using SafetyService.Data;
using SafetyService.Models;
using SafetyService.Tests.TestHelpers;

namespace SafetyService.Tests.Controllers;

public class SafetyDeletionControllerTests : IDisposable
{
    private readonly SafetyDbContext _context;
    private readonly SafetyDeletionController _controller;

    public SafetyDeletionControllerTests()
    {
        _context = TestDatabaseHelper.CreateInMemoryContext();
        var logger = Mock.Of<ILogger<SafetyDeletionController>>();
        _controller = new SafetyDeletionController(_context, logger);
    }

    [Fact]
    public async Task DeleteUserSafetyData_ReturnsZeroCounts_WhenNoData()
    {
        var result = await _controller.DeleteUserSafetyData("no-data-user");

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Equal("0,0", ok.Value);
    }

    [Fact]
    public async Task DeleteUserSafetyData_DeletesReportsAndBlocks()
    {
        // Seed data
        _context.Reports.Add(new UserReport
        {
            ReporterId = "user-del",
            ReportedUserId = "someone",
            ReportType = ReportType.Spam,
            Description = "spam",
            Status = ReportStatus.Pending,
            CreatedAt = DateTime.UtcNow
        });
        _context.Reports.Add(new UserReport
        {
            ReporterId = "someone-else",
            ReportedUserId = "user-del",
            ReportType = ReportType.Harassment,
            Description = "harass",
            Status = ReportStatus.Pending,
            CreatedAt = DateTime.UtcNow
        });
        _context.BlockedUsers.Add(new BlockedUser
        {
            BlockerId = "user-del",
            BlockedUserId = "blocked-by-del",
            BlockedAt = DateTime.UtcNow
        });
        await _context.SaveChangesAsync();

        var result = await _controller.DeleteUserSafetyData("user-del");

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Equal("2,1", ok.Value);

        // Verify data is gone
        Assert.Empty(_context.Reports.Where(r => r.ReporterId == "user-del" || r.ReportedUserId == "user-del"));
        Assert.Empty(_context.BlockedUsers.Where(b => b.BlockerId == "user-del" || b.BlockedUserId == "user-del"));
    }

    [Fact]
    public async Task DeleteUserSafetyData_DoesNotDeleteOtherUsersData()
    {
        _context.Reports.Add(new UserReport
        {
            ReporterId = "other-user",
            ReportedUserId = "third-user",
            ReportType = ReportType.FakeProfile,
            Description = "fake",
            Status = ReportStatus.Pending,
            CreatedAt = DateTime.UtcNow
        });
        await _context.SaveChangesAsync();

        await _controller.DeleteUserSafetyData("delete-me");

        Assert.Single(_context.Reports);
    }

    public void Dispose() => _context.Dispose();
}
