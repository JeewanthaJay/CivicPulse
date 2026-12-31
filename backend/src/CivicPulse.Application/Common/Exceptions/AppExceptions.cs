namespace CivicPulse.Application.Common.Exceptions;

/// <summary>Maps to HTTP 404. Used when a requested resource does not exist or must not be revealed.</summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message)
    {
    }

    public NotFoundException(string entityName, object key)
        : base($"{entityName} with identifier '{key}' was not found.")
    {
    }
}

/// <summary>Maps to HTTP 403. The caller is authenticated but not allowed to perform the operation.</summary>
public sealed class ForbiddenException : Exception
{
    public ForbiddenException(string message = "You do not have permission to perform this action.") : base(message)
    {
    }
}

/// <summary>Maps to HTTP 409. Used for uniqueness and state conflicts.</summary>
public sealed class ConflictException : Exception
{
    public ConflictException(string message) : base(message)
    {
    }
}

/// <summary>Maps to HTTP 401. Credentials or tokens are missing, invalid or expired.</summary>
public sealed class UnauthorizedException : Exception
{
    public UnauthorizedException(string message = "Authentication is required.") : base(message)
    {
    }
}

/// <summary>Maps to HTTP 400 for request-level business validation that is not a FluentValidation rule.</summary>
public sealed class BadRequestException : Exception
{
    public BadRequestException(string message) : base(message)
    {
    }
}
