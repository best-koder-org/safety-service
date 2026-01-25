namespace SafetyService.Models;

public enum ReportType
{
    InappropriateProfile,
    InappropriatePhoto,
    InappropriateMessage,
    Harassment,
    Spam,
    FakeProfile,
    Underage,
    Other
}

public enum ReportStatus
{
    Pending,
    UnderReview,
    Resolved,
    Dismissed
}

public class UserReport
{
    public int Id { get; set; }
    public string ReporterId { get; set; } = string.Empty;
    public string ReportedUserId { get; set; } = string.Empty;
    public ReportType ReportType { get; set; }
    public string Description { get; set; } = string.Empty;
    public ReportStatus Status { get; set; } = ReportStatus.Pending;
    public DateTime CreatedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedBy { get; set; }
    public string? Resolution { get; set; }
    public string? ContextData { get; set; }
}
