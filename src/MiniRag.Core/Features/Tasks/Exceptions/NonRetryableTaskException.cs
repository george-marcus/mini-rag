namespace MiniRag.Core.Features.Tasks.Exceptions;

public sealed class NonRetryableTaskException : Exception
{
    public NonRetryableTaskException(string message) : base(message) { }
    public NonRetryableTaskException(string message, Exception innerException) : base(message, innerException) { }
}
