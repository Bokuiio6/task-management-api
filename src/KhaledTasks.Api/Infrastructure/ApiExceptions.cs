namespace KhaledTasks.Api.Infrastructure;

/// <summary>Base class for expected, mapped API failures.</summary>
public class ApiException : Exception
{
    public ApiException(int statusCode, string title, string detail, IDictionary<string, object?>? extensions = null)
        : base(detail)
    {
        StatusCode = statusCode;
        Title = title;
        Extensions = extensions;
    }

    public int StatusCode { get; }
    public string Title { get; }
    public IDictionary<string, object?>? Extensions { get; }
}

public sealed class ValidationFailedException : ApiException
{
    public ValidationFailedException(IDictionary<string, string[]> errors)
        : base(StatusCodes.Status400BadRequest, "One or more validation errors occurred.",
               "Check the errors collection for the fields that failed validation.",
               new Dictionary<string, object?> { ["errors"] = errors })
    {
    }
}

public sealed class AuthenticationFailedException : ApiException
{
    public AuthenticationFailedException(string detail)
        : base(StatusCodes.Status401Unauthorized, "Authentication failed.", detail)
    {
    }
}

public sealed class ForbiddenOperationException : ApiException
{
    public ForbiddenOperationException(string detail)
        : base(StatusCodes.Status403Forbidden, "You are not allowed to perform this action.", detail)
    {
    }
}

public sealed class ResourceNotFoundException : ApiException
{
    public ResourceNotFoundException(string detail)
        : base(StatusCodes.Status404NotFound, "Resource not found.", detail)
    {
    }
}

public sealed class ConflictException : ApiException
{
    public ConflictException(string detail)
        : base(StatusCodes.Status409Conflict, "The request conflicts with the current state.", detail)
    {
    }
}
