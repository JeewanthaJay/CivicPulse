namespace CivicPulse.Domain.Exceptions;

/// <summary>
/// Raised when an operation would violate a domain invariant or business rule.
/// The API maps this to HTTP 400 (or 409 for state conflicts) without leaking internals.
/// </summary>
public class DomainException : Exception
{
    public DomainException(string message) : base(message)
    {
    }

    public DomainException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
