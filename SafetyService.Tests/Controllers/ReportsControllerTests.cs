using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using SafetyService.Controllers;
using SafetyService.Data;
using SafetyService.DTOs;
using SafetyService.Tests.TestHelpers;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Claims;

namespace SafetyService.Tests.Controllers;

public class ReportsControllerTests : IDisposable
{
    private readonly SafetyDbContext _context;
    private readonly ReportsController _controller;
    private const string TestUserId = "reporter-1";

    public ReportsControllerTests()
    {
        _context = TestDatabaseHelper.CreateInMemoryContext();
        var logger = Mock.Of<ILogger<ReportsController>>();
        var httpClientFactory = Mock.Of<IHttpClientFactory>();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>()).Build();
        _controller = new ReportsController(_context, logger, httpClientFactory, config);
        SetUser(_controller, TestUserId);
    }

    [Fact]
    public async Task CreateReport_ReturnsCreated_WhenValid()
    {
        var request = new CreateReportRequest
        {
            ReportedUserId = "offender-1",
            ReportType = "Harassment",
            Description = "Sent threatening messages"
        };

        var result = await _controller.CreateReport(request);

        var created = Assert.IsType<CreatedAtActionResult>(result);
        var response = Assert.IsType<ReportResponse>(created.Value);
        Assert.Equal("offender-1", response.ReportedUserId);
        Assert.Equal("Harassment", response.ReportType);
        Assert.Equal("Pending", response.Status);
    }

    [Fact]
    public async Task CreateReport_ReturnsBadRequest_WhenSelfReport()
    {
        var request = new CreateReportRequest
        {
            ReportedUserId = TestUserId,
            ReportType = "Spam",
            Description = "test"
        };

        var result = await _controller.CreateReport(request);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task CreateReport_ReturnsBadRequest_WhenInvalidReportType()
    {
        var request = new CreateReportRequest
        {
            ReportedUserId = "someone",
            ReportType = "NotARealType",
            Description = "test"
        };

        var result = await _controller.CreateReport(request);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task GetReport_ReturnsOk_WhenExists()
    {
        // Create a report first
        var request = new CreateReportRequest
        {
            ReportedUserId = "offender-2",
            ReportType = "Spam",
            Description = "Spam account"
        };
        var createResult = (CreatedAtActionResult)await _controller.CreateReport(request);
        var created = (ReportResponse)createResult.Value!;

        // Switch to moderator role
        SetUser(_controller, "mod-1", "admin");

        var result = await _controller.GetReport(created.Id);

        var ok = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ReportResponse>(ok.Value);
        Assert.Equal("Spam", response.ReportType);
    }

    [Fact]
    public async Task GetReport_ReturnsNotFound_WhenMissing()
    {
        SetUser(_controller, "mod-1", "admin");

        var result = await _controller.GetReport(999);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task UpdateReportStatus_ChangesStatus()
    {
        // Create report
        var createReq = new CreateReportRequest
        {
            ReportedUserId = "offender-3",
            ReportType = "FakeProfile",
            Description = "Fake photos"
        };
        var createResult = (CreatedAtActionResult)await _controller.CreateReport(createReq);
        var created = (ReportResponse)createResult.Value!;

        // Switch to moderator
        SetUser(_controller, "mod-1", "admin");

        var updateReq = new UpdateReportStatusRequest
        {
            Status = "Resolved",
            Resolution = "User banned for fake profile"
        };
        var result = await _controller.UpdateReportStatus(created.Id, updateReq);

        var ok = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ReportResponse>(ok.Value);
        Assert.Equal("Resolved", response.Status);
    }

    [Fact]
    public async Task UpdateReportStatus_ReturnsBadRequest_WhenInvalidStatus()
    {
        // Create report
        var createReq = new CreateReportRequest
        {
            ReportedUserId = "offender-4",
            ReportType = "Spam",
            Description = "test"
        };
        var createResult = (CreatedAtActionResult)await _controller.CreateReport(createReq);
        var created = (ReportResponse)createResult.Value!;

        SetUser(_controller, "mod-1", "admin");

        var result = await _controller.UpdateReportStatus(created.Id, new UpdateReportStatusRequest { Status = "Invalid" });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task GetMyReports_ReturnsOnlyCurrentUserReports()
    {
        // Create 2 reports as TestUserId
        await _controller.CreateReport(new CreateReportRequest { ReportedUserId = "a", ReportType = "Spam", Description = "x" });
        await _controller.CreateReport(new CreateReportRequest { ReportedUserId = "b", ReportType = "Spam", Description = "y" });

        var result = await _controller.GetMyReports();

        var ok = Assert.IsType<OkObjectResult>(result);
        var json = ok.Value!;
        var reportsProp = json.GetType().GetProperty("reports")!;
        var reports = (IEnumerable<ReportResponse>)reportsProp.GetValue(json)!;
        Assert.Equal(2, reports.Count());
        Assert.All(reports, r => Assert.Equal(TestUserId, r.ReporterId));
    }

    public void Dispose() => _context.Dispose();

    private static void SetUser(ControllerBase controller, string userId, string? role = null)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId) };
        if (role != null) claims.Add(new Claim(ClaimTypes.Role, role));
        var identity = new ClaimsIdentity(claims, "TestAuth");
        var principal = new ClaimsPrincipal(identity);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = principal }
        };
    }
}
