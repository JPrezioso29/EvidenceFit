namespace EvidenceFit.App;

/// <summary>An error the user caused and can fix (bad input, missing prerequisite). Its message is shown to them.</summary>
public sealed class UserFacingException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
