namespace SafetyService.Models;

public class ForumPost
{
    public int Id { get; set; }
    public string AuthorId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string Category { get; set; } = "general"; // general, dating-advice, success-stories, rant
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EditedAt { get; set; }
    public bool IsDeleted { get; set; } = false;
    public int VoteScore { get; set; } = 0;   // denormalized: sum of votes
    public int CommentCount { get; set; } = 0; // denormalized
    public ICollection<ForumVote> Votes { get; set; } = new List<ForumVote>();
}
