namespace CultureGuard.Models;

public enum CultureGuardErrorCode
{
    InvalidArguments,
    ProjectNotFound,
    MultipleTargetFrameworks,
    UnsupportedRunner,
    BuildFailed,
    UnapplicableCulture,
    EmptyTestSuite,
    RunnerError,
    MissingReport
}

public sealed class CultureGuardException : Exception
{
    public CultureGuardErrorCode Code { get; }
    public string? Details { get; }

    public CultureGuardException(CultureGuardErrorCode code, string message, string? details = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        Details = details;
    }
}
