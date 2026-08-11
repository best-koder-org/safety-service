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
[Route("api/safety/block")]
[Authorize]
public class BlockingController : ControllerBase
{
    private readonly SafetyDbContext _context;
    private readonly ILogger<BlockingController> _logger;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public BlockingController(
        SafetyDbContext context,
        ILogger<BlockingController> logger,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _context = context;
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    /// <summary>
    /// Block a user
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> BlockUser([FromBody] BlockUserRequest request)
    {
        var blockerId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
                       ?? User.FindFirst("sub")?.Value;

        if (string.IsNullOrEmpty(blockerId))
        {
            return Unauthorized(new { error = "User ID not found in token" });
        }

        // Prevent self-blocking
        if (blockerId == request.BlockedUserId)
        {
            return BadRequest(new { error = "Cannot block yourself" });
        }

        // Check if already blocked - idempotent operation
        var existingBlock = await _context.BlockedUsers
            .FirstOrDefaultAsync(b => b.BlockerId == blockerId && b.BlockedUserId == request.BlockedUserId);

        if (existingBlock != null)
        {
            // Return success - idempotent operation
            return Ok(new BlockedUserResponse
            {
                Id = existingBlock.Id,
                BlockedUserId = existingBlock.BlockedUserId,
                BlockedAt = existingBlock.BlockedAt,
                Reason = existingBlock.Reason
            });
        }

        var block = new BlockedUser
        {
            BlockerId = blockerId,
            BlockedUserId = request.BlockedUserId,
            BlockedAt = DateTime.UtcNow,
            Reason = request.Reason
        };

        _context.BlockedUsers.Add(block);
        await _context.SaveChangesAsync();

        // Fire-and-forget: notify reputation-service of the block
        _ = NotifyReputationAsync(blockerId, request.BlockedUserId, request.Reason);

        _logger.LogInformation("User {BlockerId} blocked user {BlockedUserId}",
            blockerId, request.BlockedUserId);

        return CreatedAtAction(nameof(IsBlocked), new { userId = request.BlockedUserId }, new BlockedUserResponse
        {
            Id = block.Id,
            BlockedUserId = block.BlockedUserId,
            BlockedAt = block.BlockedAt,
            Reason = block.Reason
        });
    }

    /// <summary>
    /// Unblock a user
    /// </summary>
    [HttpDelete("{blockedUserId}")]
    public async Task<IActionResult> UnblockUser(string blockedUserId)
    {
        var blockerId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
                       ?? User.FindFirst("sub")?.Value;

        if (string.IsNullOrEmpty(blockerId))
        {
            return Unauthorized();
        }

        var block = await _context.BlockedUsers
            .FirstOrDefaultAsync(b => b.BlockerId == blockerId && b.BlockedUserId == blockedUserId);

        if (block == null)
        {
            return NotFound(new { error = "Block not found" });
        }

        _context.BlockedUsers.Remove(block);
        await _context.SaveChangesAsync();

        _logger.LogInformation("User {BlockerId} unblocked user {BlockedUserId}",
            blockerId, blockedUserId);

        return NoContent();
    }

    /// <summary>
    /// Get list of users the current user has blocked
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetBlockedUsers()
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
                    ?? User.FindFirst("sub")?.Value;

        if (string.IsNullOrEmpty(userId))
        {
            return Unauthorized();
        }

        var blockedUsers = await _context.BlockedUsers
            .Where(b => b.BlockerId == userId)
            .OrderByDescending(b => b.BlockedAt)
            .Select(b => new BlockedUserResponse
            {
                Id = b.Id,
                BlockedUserId = b.BlockedUserId,
                BlockedAt = b.BlockedAt,
                Reason = b.Reason
            })
            .ToListAsync();

        return Ok(blockedUsers);
    }

    /// <summary>
    /// Check if current user has blocked a specific user
    /// </summary>
    [HttpGet("{userId}")]
    public async Task<IActionResult> IsBlocked(string userId)
    {
        var blockerId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value 
                       ?? User.FindFirst("sub")?.Value;

        if (string.IsNullOrEmpty(blockerId))
        {
            return Unauthorized();
        }

        var isBlocked = await _context.BlockedUsers
            .AnyAsync(b => b.BlockerId == blockerId && b.BlockedUserId == userId);

        return Ok(new { userId, isBlocked });
    }

    /// <summary>
    /// Check if two users have each other blocked (used by messaging/matching services)
    /// </summary>
    [HttpGet("mutual-check")]
    [AllowAnonymous] // Service-to-service call
    public async Task<IActionResult> MutualBlockCheck([FromQuery] string userId1, [FromQuery] string userId2)
    {
        if (string.IsNullOrEmpty(userId1) || string.IsNullOrEmpty(userId2))
        {
            return BadRequest(new { error = "Both userId1 and userId2 are required" });
        }

        var isBlocked = await _context.BlockedUsers
            .AnyAsync(b => 
                (b.BlockerId == userId1 && b.BlockedUserId == userId2) ||
                (b.BlockerId == userId2 && b.BlockedUserId == userId1));

        return Ok(new { userId1, userId2, isBlocked });
    }

    private async Task NotifyReputationAsync(string blockerId, string blockedUserId, string? reason)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("ReputationService");
            var payload = new
            {
                targetKeycloakId = blockedUserId,
                actorKeycloakId = blockerId,
                reason = reason ?? "User blocked",
                status = "Resolved"
            };
            var json = JsonSerializer.Serialize(payload);
            var httpContent = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await client.PostAsync("/api/reputation/internal/record-block", httpContent);
            if (!response.IsSuccessStatusCode)
                _logger.LogWarning("Reputation hook failed: {StatusCode}", response.StatusCode);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to notify reputation-service of block");
        }
    }

}
