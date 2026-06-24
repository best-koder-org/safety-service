using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using SafetyService.Controllers;
using SafetyService.Tests.TestHelpers;
using System.Security.Claims;

namespace SafetyService.Tests.Controllers;

public class ForumControllerTests : IDisposable
{
    private readonly Data.SafetyDbContext _context;
    private readonly ForumController _controller;
    private const string AuthorId = "author-1";
    private const string OtherId = "other-2";

    public ForumControllerTests()
    {
        _context = TestDatabaseHelper.CreateInMemoryContext();
        var logger = Mock.Of<ILogger<ForumController>>();
        _controller = new ForumController(_context, logger);
        SetUser(_controller, AuthorId);
    }

    // ─── Create ────────────────────────────────────────────────

    [Fact]
    public async Task Create_ReturnsCreated_WhenValid()
    {
        var result = await _controller.Create(new CreatePostRequest("My Title", "My body text here.", "general"));

        var created = Assert.IsType<CreatedAtActionResult>(result);
        Assert.Equal(201, created.StatusCode);
    }

    [Fact]
    public async Task Create_ReturnsBadRequest_WhenTitleEmpty()
    {
        var result = await _controller.Create(new CreatePostRequest("", "Body text.", "general"));
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Create_ReturnsBadRequest_WhenInvalidCategory()
    {
        var result = await _controller.Create(new CreatePostRequest("Title", "Body", "hacking"));
        Assert.IsType<BadRequestObjectResult>(result);
    }

    // ─── List ──────────────────────────────────────────────────

    [Fact]
    public async Task List_ReturnsPosts_Ordered()
    {
        await _controller.Create(new CreatePostRequest("Post A", "Body A", "general"));
        await _controller.Create(new CreatePostRequest("Post B", "Body B", "dating-advice"));

        var result = await _controller.List(null, 1, 20);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.NotNull(ok.Value);
    }

    [Fact]
    public async Task List_FiltersBy_Category()
    {
        await _controller.Create(new CreatePostRequest("Post A", "Body A", "general"));
        await _controller.Create(new CreatePostRequest("Post B", "Body B", "rant"));

        var result = await _controller.List("rant", 1, 20);

        var ok = Assert.IsType<OkObjectResult>(result);
        var posts = ok.Value as System.Collections.IEnumerable;
        Assert.NotNull(posts);
        var list = posts.Cast<object>().ToList();
        Assert.Single(list);
    }

    // ─── Vote ──────────────────────────────────────────────────

    [Fact]
    public async Task Vote_Upvote_IncreasesScore()
    {
        await _controller.Create(new CreatePostRequest("Title", "Body", "general"));
        var post = _context.ForumPosts.First();

        // Switch to other user to vote
        SetUser(_controller, OtherId);
        var result = await _controller.Vote(post.Id, new VoteRequest(1));

        Assert.IsType<OkObjectResult>(result);
        var updated = await _context.ForumPosts.FindAsync(post.Id);
        Assert.Equal(1, updated!.VoteScore);
    }

    [Fact]
    public async Task Vote_CannotVoteOnOwnPost()
    {
        await _controller.Create(new CreatePostRequest("Title", "Body", "general"));
        var post = _context.ForumPosts.First();

        var result = await _controller.Vote(post.Id, new VoteRequest(1));
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Vote_Toggle_RemovesVote()
    {
        await _controller.Create(new CreatePostRequest("Title", "Body", "general"));
        var post = _context.ForumPosts.First();
        SetUser(_controller, OtherId);

        // Vote up
        await _controller.Vote(post.Id, new VoteRequest(1));
        // Toggle (same value) — removes vote
        await _controller.Vote(post.Id, new VoteRequest(1));

        var updated = await _context.ForumPosts.FindAsync(post.Id);
        Assert.Equal(0, updated!.VoteScore);
    }

    // ─── Delete ────────────────────────────────────────────────

    [Fact]
    public async Task Delete_SoftDeletes_OwnPost()
    {
        await _controller.Create(new CreatePostRequest("Title", "Body", "general"));
        var post = _context.ForumPosts.First();

        var result = await _controller.Delete(post.Id);

        Assert.IsType<NoContentResult>(result);
        var updated = await _context.ForumPosts.FindAsync(post.Id);
        Assert.True(updated!.IsDeleted);
    }

    [Fact]
    public async Task Delete_Forbids_OtherUsersPost()
    {
        await _controller.Create(new CreatePostRequest("Title", "Body", "general"));
        var post = _context.ForumPosts.First();

        SetUser(_controller, OtherId);
        var result = await _controller.Delete(post.Id);

        Assert.IsType<ForbidResult>(result);
    }

    // ─── Helpers ───────────────────────────────────────────────

    private static void SetUser(ControllerBase controller, string userId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId),
            new("sub", userId)
        };
        var identity = new ClaimsIdentity(claims, "Test");
        var principal = new ClaimsPrincipal(identity);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = principal }
        };
    }

    public void Dispose() => _context.Dispose();
}
