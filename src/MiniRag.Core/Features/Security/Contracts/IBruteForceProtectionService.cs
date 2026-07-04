namespace MiniRag.Core.Features.Security.Contracts;

public interface IBruteForceProtectionService
{
    Task<bool> IsLockedOutAsync(string identifier);
    Task<TimeSpan?> GetRemainingLockoutTimeAsync(string identifier);
    Task RecordFailedAttemptAsync(string identifier);
    Task RecordSuccessfulAttemptAsync(string identifier);
    Task<int> GetRemainingAttemptsAsync(string identifier);
}
