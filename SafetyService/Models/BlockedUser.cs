namespace SafetyService.Models;

public class BlockedUser
{
    public int Id { get; set; }
    public string BlockerId { get; set; } = string.Empty;
    public string BlockedUserId { get; set; } = string.Empty;
    public DateTime BlockedAt { get; set; }
    public string? Reason { get; set; }
}
