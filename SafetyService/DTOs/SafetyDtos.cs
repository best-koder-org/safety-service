using SafetyService.Models;

namespace SafetyService.DTOs;

public record BlockUserRequest(string UserId, string? Reason);
public record UnblockUserRequest(string UserId);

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
