using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SafetyService.Data;
using SafetyService.Models;
using System.Security.Claims;

namespace SafetyService.Controllers;

[ApiController]
[Route("api/forum")]
[Authorize]
public class ForumController : ControllerBase
{
    private readonly SafetyDbContext _db;
    private readonly ILogger<ForumController> _logger;

    private static readonly HashSet<string> ValidCategories =
        new() { "general", "dating-advice", "success-stories", "rant" };

    public ForumController(SafetyDbContext db, ILogger<ForumController> logger)
    {
        _db = db;
        _logger = logger;
    }

    private string? UserId => User.FindFirst(ClaimTypes.NameIdentifier)?.Value
        ?? User.FindFirst("sub")?.Value;

    /// <summary>List posts — sorted by hot score (votes + recency).</summary>
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? category,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        if (pageSize > 50) pageSize = 50;
        var skip = (page - 1) * pageSize;

        var query = _db.ForumPosts
            .Where(p => !p.IsDeleted)
            .AsQueryable();

        if (!string.IsNullOrEmpty(category) && ValidCategories.Contains(category))
            query = query.Where(p => p.Category == category);

        // Hot sort: score weighted by recency (Wilson-lite: voteScore / age^0.8)
        var posts = await query
            .OrderByDescending(p => p.VoteScore * 10 + (DateTime.UtcNow - p.CreatedAt).TotalHours < 48 ? 100 : 0)
            .ThenByDescending(p => p.CreatedAt)
            .Skip(skip)
            .Take(pageSize)
            .Select(p => new
            {
                p.Id,
                p.AuthorId,
                p.Title,
                p.Body,
                p.Category,
                p.CreatedAt,
                p.EditedAt,
                p.VoteScore,
                p.CommentCount
            })
            .ToListAsync();

        return Ok(posts);
    }

    /// <summary>Get a single post by id.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var post = await _db.ForumPosts
            .Where(p => p.Id == id && !p.IsDeleted)
            .Select(p => new
            {
                p.Id,
                p.AuthorId,
                p.Title,
                p.Body,
                p.Category,
                p.CreatedAt,
                p.EditedAt,
                p.VoteScore,
                p.CommentCount
            })
            .FirstOrDefaultAsync();

        return post is null ? NotFound() : Ok(post);
    }

    /// <summary>Create a new post.</summary>
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreatePostRequest req)
    {
        var userId = UserId;
        if (userId is null) return Unauthorized();

        if (string.IsNullOrWhiteSpace(req.Title) || req.Title.Length > 200)
            return BadRequest("Title must be 1-200 characters.");

        if (string.IsNullOrWhiteSpace(req.Body) || req.Body.Length > 5000)
            return BadRequest("Body must be 1-5000 characters.");

        var category = req.Category?.ToLowerInvariant() ?? "general";
        if (!ValidCategories.Contains(category))
            return BadRequest($"Category must be one of: {string.Join(", ", ValidCategories)}");

        var post = new ForumPost
        {
            AuthorId = userId,
            Title = req.Title.Trim(),
            Body = req.Body.Trim(),
            Category = category,
        };

        _db.ForumPosts.Add(post);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Forum post {PostId} created by {UserId}", post.Id, userId);
        return CreatedAtAction(nameof(Get), new { id = post.Id }, new { post.Id });
    }

    /// <summary>Edit own post (within 30 min).</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Edit(int id, [FromBody] EditPostRequest req)
    {
        var userId = UserId;
        if (userId is null) return Unauthorized();

        var post = await _db.ForumPosts.FindAsync(id);
        if (post is null || post.IsDeleted) return NotFound();
        if (post.AuthorId != userId) return Forbid();
        if ((DateTime.UtcNow - post.CreatedAt).TotalMinutes > 30)
            return BadRequest("Posts can only be edited within 30 minutes of creation.");

        if (!string.IsNullOrWhiteSpace(req.Title) && req.Title.Length <= 200)
            post.Title = req.Title.Trim();

        if (!string.IsNullOrWhiteSpace(req.Body) && req.Body.Length <= 5000)
            post.Body = req.Body.Trim();

        post.EditedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Soft-delete own post.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var userId = UserId;
        if (userId is null) return Unauthorized();

        var post = await _db.ForumPosts.FindAsync(id);
        if (post is null || post.IsDeleted) return NotFound();
        if (post.AuthorId != userId) return Forbid();

        post.IsDeleted = true;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Upvote or downvote a post. Calling again with the same value removes the vote (toggle).</summary>
    [HttpPost("{id:int}/vote")]
    public async Task<IActionResult> Vote(int id, [FromBody] VoteRequest req)
    {
        var userId = UserId;
        if (userId is null) return Unauthorized();

        if (req.Value != 1 && req.Value != -1)
            return BadRequest("Vote value must be 1 or -1.");

        var post = await _db.ForumPosts.FindAsync(id);
        if (post is null || post.IsDeleted) return NotFound();
        if (post.AuthorId == userId) return BadRequest("Cannot vote on your own post.");

        var existing = await _db.ForumVotes
            .FirstOrDefaultAsync(v => v.PostId == id && v.VoterId == userId);

        if (existing is not null)
        {
            if (existing.Value == req.Value)
            {
                // Toggle off
                post.VoteScore -= existing.Value;
                _db.ForumVotes.Remove(existing);
            }
            else
            {
                // Change vote
                post.VoteScore -= existing.Value;
                post.VoteScore += req.Value;
                existing.Value = req.Value;
                existing.VotedAt = DateTime.UtcNow;
            }
        }
        else
        {
            _db.ForumVotes.Add(new ForumVote
            {
                PostId = id,
                VoterId = userId,
                Value = req.Value
            });
            post.VoteScore += req.Value;
        }

        await _db.SaveChangesAsync();
        return Ok(new { post.VoteScore });
    }
}

public record CreatePostRequest(string Title, string Body, string? Category);
public record EditPostRequest(string? Title, string? Body);
public record VoteRequest(int Value);
