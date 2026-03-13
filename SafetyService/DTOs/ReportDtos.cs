using SafetyService.Models;

namespace SafetyService.DTOs;

/// <summary>
/// Request to create a new safety report
/// </summary>
public class CreateReportRequest
{
    public string ReportedUserId { get; set; } = string.Empty;
    public string ReportType { get; set; } = string.Empty; // Maps to ReportType enum
    public string Description { get; set; } = string.Empty;
    public string? ContextData { get; set; } // JSON metadata (messageId, photoId, etc.)
}

/// <summary>
/// Response after creating a report
/// </summary>
public class ReportResponse
{
    public int Id { get; set; }
    public string ReporterId { get; set; } = string.Empty;
    public string ReportedUserId { get; set; } = string.Empty;
    public string ReportType { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// Request to update report status (moderator action)
/// </summary>
public class UpdateReportStatusRequest
{
    public string Status { get; set; } = string.Empty; // Pending, UnderReview, Resolved, Dismissed
    public string? Resolution { get; set; }
}

/// <summary>
/// Request to block a user
/// </summary>
public class BlockUserRequest
{
    public string BlockedUserId { get; set; } = string.Empty;
    public string? Reason { get; set; }
}

/// <summary>
/// Response with blocked user info
/// </summary>
public class BlockedUserResponse
{
    public int Id { get; set; }
    public string BlockedUserId { get; set; } = string.Empty;
    public DateTime BlockedAt { get; set; }
    public string? Reason { get; set; }
}

// Keep old DTOs for backward compatibility
public record ReportUserRequest(
    string ReportedUserId,
    ReportType ReportType,
    string Description,
    string? ContextData
);

public record BlockedUserDto(
    int Id,
    string BlockedUserId,
    DateTime BlockedAt,
    string? Reason
);

public record UserReportDto( 
    int Id,
    string ReportedUserId,
    ReportType ReportType,
    ReportStatus Status,
    string Description,
    DateTime CreatedAt,
    DateTime? ReviewedAt,
    string? Resolution
);

public record ApiResponse<T>(
    bool Success,
    T? Data,
    string? Error = null
);

public record UnblockUserRequest(string UserId);
