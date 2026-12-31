using CivicPulse.Domain.Enums;

namespace CivicPulse.Domain.Exceptions;

public sealed class InvalidStatusTransitionException : DomainException
{
    public IssueStatus From { get; }
    public IssueStatus To { get; }

    public InvalidStatusTransitionException(IssueStatus from, IssueStatus to)
        : base($"An issue cannot transition from '{from}' to '{to}'.")
    {
        From = from;
        To = to;
    }
}
