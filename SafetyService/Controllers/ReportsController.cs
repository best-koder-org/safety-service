using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SafetyService.Data;
using SafetyService.DTOs;
using SafetyService.Models;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace SafetyService.Controllers;

[ApiController]
[Route("api/safety/reports")]
[Authorize]
public class ReportsController : ControllerBase
{
    private readonly SafetyDbContext _context;
    private readonly ILogger<ReportsController> _logger;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public ReportsController(
        SafetyDbContext context,
        ILogger<ReportsController> logger,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _context = context;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    /// <summary>
    /// Create a new safety report
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CreateReport([FromBody] CreateReportRequest request)
    {
        var reporterId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
                         ?? User.FindFirst("sub")?.Value;

        if (string.IsNullOrEmpty(reporterId))
        {
            return Unauthorized(new { error = "User ID not found in token" });
        }

        // Prevent self-reporting
        if (reporterId == request.ReportedUserId)
        {
            return BadRequest(new { error = "Cannot report yourself" });
        }

        // Parse report type
        if (!Enum.TryParse<ReportType>(request.ReportType, ignoreCase: true, out var reportType))
        {
            return BadRequest(new { error = "Invalid report type" });
        }

        var report = new UserReport
        {
            ReporterId = reporterId,
            ReportedUserId = request.ReportedUserId,
            ReportType = reportType,
            Description = request.Description,
            ContextData = request.ContextData,
            Status = ReportStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        _context.Reports.Add(report);
        await _context.SaveChangesAsync();

        _logger.LogInformation("User {ReporterId} reported user {ReportedUserId} for {ReportType}",
            reporterId, request.ReportedUserId, reportType);

        return CreatedAtAction(nameof(GetReport), new { id = report.Id }, new ReportResponse
        {
            Id = report.Id,
            ReporterId = report.ReporterId,
            ReportedUserId = report.ReportedUserId,
            ReportType = report.ReportType.ToString(),
            Description = report.Description,
            Status = report.Status.ToString(),
            CreatedAt = report.CreatedAt
        });
    }

    /// <summary>
    /// Get a specific report by ID (moderators only)
    /// </summary>
    [HttpGet("{id}")]
    [Authorize(Roles = "admin,moderator")]
    public async Task<IActionResult> GetReport(int id)
    {
        var report = await _context.Reports.FindAsync(id);

        if (report == null)
        {
            return NotFound();
        }

        return Ok(new ReportResponse
        {
            Id = report.Id,
            ReporterId = report.ReporterId,
            ReportedUserId = report.ReportedUserId,
            ReportType = report.ReportType.ToString(),
            Description = report.Description,
            Status = report.Status.ToString(),
            CreatedAt = report.CreatedAt
        });
    }

    /// <summary>
    /// Get all reports (moderators only) with optional filtering
    /// </summary>
    [HttpGet]
    [Authorize(Roles = "admin,moderator")]
    public async Task<IActionResult> GetAllReports(
        [FromQuery] string? status = null,
        [FromQuery] string? reportedUserId = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var query = _context.Reports.AsQueryable();

        // Filter by status
        if (!string.IsNullOrEmpty(status) && Enum.TryParse<ReportStatus>(status, ignoreCase: true, out var statusEnum))
        {
            query = query.Where(r => r.Status == statusEnum);
        }

        // Filter by reported user
        if (!string.IsNullOrEmpty(reportedUserId))
        {
            query = query.Where(r => r.ReportedUserId == reportedUserId);
        }

        var totalCount = await query.CountAsync();
        var reports = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new ReportResponse
            {
                Id = r.Id,
                ReporterId = r.ReporterId,
                ReportedUserId = r.ReportedUserId,
                ReportType = r.ReportType.ToString(),
                Description = r.Description,
                Status = r.Status.ToString(),
                CreatedAt = r.CreatedAt
            })
            .ToListAsync();

        return Ok(new
        {
            reports,
            totalCount,
            page,
            pageSize,
            totalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
        });
    }

    /// <summary>
    /// Update report status (moderators only)
    /// </summary>
    [HttpPut("{id}/status")]
    [Authorize(Roles = "admin,moderator")]
    public async Task<IActionResult> UpdateReportStatus(int id, [FromBody] UpdateReportStatusRequest request)
    {
        var report = await _context.Reports.FindAsync(id);

        if (report == null)
        {
            return NotFound();
        }

        if (!Enum.TryParse<ReportStatus>(request.Status, ignoreCase: true, out var statusEnum))
        {
            return BadRequest(new { error = "Invalid status" });
        }

        var reviewerId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
                        ?? User.FindFirst("sub")?.Value;

        report.Status = statusEnum;
        report.Resolution = request.Resolution;
        report.ReviewedBy = reviewerId;
        report.ReviewedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        // Fire-and-forget: if resolved, notify reputation-service
        if (statusEnum == ReportStatus.Resolved)
        {
            _ = NotifyReputationAsync(report.ReporterId, report.ReportedUserId,
                request.Resolution ?? report.ReportType.ToString());
        }

        _logger.LogInformation("Moderator {ReviewerId} updated report {ReportId} to status {Status}",
            reviewerId, id, statusEnum);

        return Ok(new ReportResponse
        {
            Id = report.Id,
            ReporterId = report.ReporterId,
            ReportedUserId = report.ReportedUserId,
            ReportType = report.ReportType.ToString(),
            Description = report.Description,
            Status = report.Status.ToString(),
            CreatedAt = report.CreatedAt
        });
    }

    /// <summary>
    /// Get current user's submitted reports
    /// </summary>
    [HttpGet("my-reports")]
    public async Task<IActionResult> GetMyReports([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
                    ?? User.FindFirst("sub")?.Value;

        if (string.IsNullOrEmpty(userId))
        {
            return Unauthorized();
        }

        var totalCount = await _context.Reports.CountAsync(r => r.ReporterId == userId);
        var reports = await _context.Reports
            .Where(r => r.ReporterId == userId)
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new ReportResponse
            {
                Id = r.Id,
                ReporterId = r.ReporterId,
                ReportedUserId = r.ReportedUserId,
                ReportType = r.ReportType.ToString(),
                Description = r.Description,
                Status = r.Status.ToString(),
                CreatedAt = r.CreatedAt
            })
            .ToListAsync();

        return Ok(new
        {
            reports,
            totalCount,
            page,
            pageSize
        });
    }

    private async Task NotifyReputationAsync(string reporterId, string reportedUserId, string reason)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("ReputationService");
            var payload = new
            {
                targetKeycloakId = reportedUserId,
                actorKeycloakId = reporterId,
                reason = reason,
                status = "Resolved"
            };
            var json = JsonSerializer.Serialize(payload);
            var httpContent = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await client.PostAsync("/api/reputation/internal/record-report", httpContent);
            if (!response.IsSuccessStatusCode)
                _logger.LogWarning("Reputation hook failed: {StatusCode}", response.StatusCode);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify reputation-service of resolved report");
        }
    }

}
