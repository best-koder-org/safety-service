using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using SafetyService.Data;
using SafetyService.Models;
using SafetyService.DTOs;

namespace SafetyService.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class SafetyController : ControllerBase
{
    private readonly SafetyDbContext _context;
    private readonly ILogger<SafetyController> _logger;

    public SafetyController(SafetyDbContext context, ILogger<SafetyController> logger)
    {
        _context = context;
        _logger = logger;
    }

    private string GetUserId() => User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
        ?? User.FindFirst("sub")?.Value 
        ?? throw new UnauthorizedAccessException("User ID not found in token");

    /// <summary>
    /// Block a user
    /// </summary>
    [HttpPost("block")]
    public async Task<ActionResult<ApiResponse<BlockedUserDto>>> BlockUser([FromBody] BlockUserRequest request)
    {
        var currentUserId = GetUserId();

        if (string.IsNullOrEmpty(request.UserId))
            return BadRequest(new ApiResponse<BlockedUserDto>(false, null, "User ID is required"));

        if (currentUserId == request.UserId)
            return BadRequest(new ApiResponse<BlockedUserDto>(false, null, "Cannot block yourself"));

        // Check if already blocked
        var existing = await _context.BlockedUsers
            .FirstOrDefaultAsync(b => b.BlockerId == currentUserId && b.BlockedUserId == request.UserId);

        if (existing != null)
            return Ok(new ApiResponse<BlockedUserDto>(true, new BlockedUserDto(
                existing.Id,
                existing.BlockedUserId,
                existing.BlockedAt,
                existing.Reason
            )));

        var blocked = new BlockedUser
        {
            BlockerId = currentUserId,
            BlockedUserId = request.UserId,
            BlockedAt = DateTime.UtcNow,
            Reason = request.Reason
        };

        _context.BlockedUsers.Add(blocked);
        await _context.SaveChangesAsync();

        _logger.LogInformation("User {CurrentUser} blocked user {BlockedUser}", currentUserId, request.UserId);

        return Ok(new ApiResponse<BlockedUserDto>(true, new BlockedUserDto(
            blocked.Id,
            blocked.BlockedUserId,
            blocked.BlockedAt,
            blocked.Reason
        )));
    }

    /// <summary>
    /// Unblock a user
    /// </summary>
    [HttpPost("unblock")]
    public async Task<ActionResult<ApiResponse<bool>>> UnblockUser([FromBody] UnblockUserRequest request)
    {
        var currentUserId = GetUserId();

        var blocked = await _context.BlockedUsers
            .FirstOrDefaultAsync(b => b.BlockerId == currentUserId && b.BlockedUserId == request.UserId);

        if (blocked == null)
            return NotFound(new ApiResponse<bool>(false, false, "Block record not found"));

        _context.BlockedUsers.Remove(blocked);
        await _context.SaveChangesAsync();

        _logger.LogInformation("User {CurrentUser} unblocked user {UnblockedUser}", currentUserId, request.UserId);

        return Ok(new ApiResponse<bool>(true, true));
    }

    /// <summary>
    /// Get list of blocked users
    /// </summary>
    [HttpGet("blocked")]
    public async Task<ActionResult<ApiResponse<List<BlockedUserDto>>>> GetBlockedUsers()
    {
        var currentUserId = GetUserId();

        var blocked = await _context.BlockedUsers
            .Where(b => b.BlockerId == currentUserId)
            .OrderByDescending(b => b.BlockedAt)
            .Select(b => new BlockedUserDto(
                b.Id,
                b.BlockedUserId,
                b.BlockedAt,
                b.Reason
            ))
            .ToListAsync();

        return Ok(new ApiResponse<List<BlockedUserDto>>(true, blocked));
    }

    /// <summary>
    /// Check if current user has blocked a specific user
    /// </summary>
    [HttpGet("is-blocked/{userId}")]
    public async Task<ActionResult<ApiResponse<bool>>> IsUserBlocked(string userId)
    {
        var currentUserId = GetUserId();

        var isBlocked = await _context.BlockedUsers
            .AnyAsync(b => b.BlockerId == currentUserId && b.BlockedUserId == userId);

        return Ok(new ApiResponse<bool>(true, isBlocked));
    }

    /// <summary>
    /// Report a user
    /// </summary>
    [HttpPost("report")]
    public async Task<ActionResult<ApiResponse<UserReportDto>>> ReportUser([FromBody] ReportUserRequest request)
    {
        var currentUserId = GetUserId();

        if (string.IsNullOrEmpty(request.ReportedUserId))
            return BadRequest(new ApiResponse<UserReportDto>(false, null, "Reported user ID is required"));

        if (currentUserId == request.ReportedUserId)
            return BadRequest(new ApiResponse<UserReportDto>(false, null, "Cannot report yourself"));

        if (string.IsNullOrWhiteSpace(request.Description))
            return BadRequest(new ApiResponse<UserReportDto>(false, null, "Description is required"));

        var report = new UserReport
        {
            ReporterId = currentUserId,
            ReportedUserId = request.ReportedUserId,
            ReportType = request.ReportType,
            Description = request.Description,
            ContextData = request.ContextData,
            Status = ReportStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        _context.Reports.Add(report);
        await _context.SaveChangesAsync();

        _logger.LogWarning("User {Reporter} reported user {Reported} for {ReportType}", 
            currentUserId, request.ReportedUserId, request.ReportType);

        return Ok(new ApiResponse<UserReportDto>(true, new UserReportDto(
            report.Id,
            report.ReportedUserId,
            report.ReportType,
            report.Status,
            report.Description,
            report.CreatedAt,
            report.ReviewedAt,
            report.Resolution
        )));
    }

    /// <summary>
    /// Get user's own reports
    /// </summary>
    [HttpGet("reports/my")]
    public async Task<ActionResult<ApiResponse<List<UserReportDto>>>> GetMyReports()
    {
        var currentUserId = GetUserId();

        var reports = await _context.Reports
            .Where(r => r.ReporterId == currentUserId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new UserReportDto(
                r.Id,
                r.ReportedUserId,
                r.ReportType,
                r.Status,
                r.Description,
                r.CreatedAt,
                r.ReviewedAt,
                r.Resolution
            ))
            .ToListAsync();

        return Ok(new ApiResponse<List<UserReportDto>>(true, reports));
    }

    /// <summary>
    /// Admin: Get all pending reports
    /// </summary>
    [HttpGet("admin/reports")]
    [Authorize(Roles = "Admin,Moderator")]
    public async Task<ActionResult<ApiResponse<List<UserReportDto>>>> GetPendingReports(
        [FromQuery] ReportStatus? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var query = _context.Reports.AsQueryable();

        if (status.HasValue)
            query = query.Where(r => r.Status == status.Value);

        var reports = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new UserReportDto(
                r.Id,
                r.ReportedUserId,
                r.ReportType,
                r.Status,
                r.Description,
                r.CreatedAt,
                r.ReviewedAt,
                r.Resolution
            ))
            .ToListAsync();

        return Ok(new ApiResponse<List<UserReportDto>>(true, reports));
    }

    /// <summary>
    /// Admin: Resolve a report
    /// </summary>
    [HttpPost("admin/reports/{reportId}/resolve")]
    [Authorize(Roles = "Admin,Moderator")]
    public async Task<ActionResult<ApiResponse<bool>>> ResolveReport(
        int reportId,
        [FromBody] ResolveReportRequest request)
    {
        var adminId = GetUserId();

        var report = await _context.Reports.FindAsync(reportId);
        if (report == null)
            return NotFound(new ApiResponse<bool>(false, false, "Report not found"));

        report.Status = ReportStatus.Resolved;
        report.ReviewedAt = DateTime.UtcNow;
        report.ReviewedBy = adminId;
        report.Resolution = request.Resolution;

        await _context.SaveChangesAsync();

        _logger.LogInformation("Admin {AdminId} resolved report {ReportId}", adminId, reportId);

        return Ok(new ApiResponse<bool>(true, true));
    }
}

public record ResolveReportRequest(string Resolution);
