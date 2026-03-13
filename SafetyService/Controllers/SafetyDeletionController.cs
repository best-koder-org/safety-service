using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SafetyService.Data;

namespace SafetyService.Controllers;

[ApiController]
[Route("api/safety")]
public class SafetyDeletionController : ControllerBase
{
    private readonly SafetyDbContext _context;
    private readonly ILogger<SafetyDeletionController> _logger;

    public SafetyDeletionController(SafetyDbContext context, ILogger<SafetyDeletionController> logger)
    {
        _context = context;
        _logger = logger;
    }

    /// <summary>
    /// Cascade delete all safety data for a user (called during account deletion)
    /// Returns format: "reportsCount,blocksCount"
    /// </summary>
    [HttpDelete("user/{userId}")]
    [AllowAnonymous] // Service-to-service call from UserService
    public async Task<IActionResult> DeleteUserSafetyData(string userId)
    {
        try
        {
            // Delete reports where user is reporter or reported
            var reports = await _context.Reports
                .Where(r => r.ReporterId == userId || r.ReportedUserId == userId)
                .ToListAsync();

            var reportsCount = reports.Count();

            if (reportsCount > 0)
            {
                _context.Reports.RemoveRange(reports);
            }

            // Delete blocks where user is blocker or blocked
            var blocks = await _context.BlockedUsers
                .Where(b => b.BlockerId == userId || b.BlockedUserId == userId)
                .ToListAsync();

            var blocksCount = blocks.Count();

            if (blocksCount > 0)
            {
                _context.BlockedUsers.RemoveRange(blocks);
            }

            if (reportsCount > 0 || blocksCount > 0)
            {
                await _context.SaveChangesAsync();
                _logger.LogInformation("Deleted {ReportsCount} reports and {BlocksCount} blocks for user {UserId}",
                    reportsCount, blocksCount, userId);
            }

            return Ok($"{reportsCount},{blocksCount}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting safety data for user {UserId}", userId);
            return StatusCode(500, "0,0"); // Return zero counts on error
        }
    }
}
