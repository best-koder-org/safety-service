namespace SafetyService.Models;

public class ForumVote
{
    public int Id { get; set; }
    public int PostId { get; set; }
    public string VoterId { get; set; } = string.Empty;
    public int Value { get; set; } = 1; // 1 = upvote, -1 = downvote
    public DateTime VotedAt { get; set; } = DateTime.UtcNow;
    public ForumPost Post { get; set; } = null!;
}
