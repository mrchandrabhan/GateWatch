using System.Security.Cryptography;
using System.Text;

namespace GateWatch.Api;

/// <summary>Checks the shared key that callers must send to change anything.</summary>
public sealed class ApiKeyValidator
{
    public const string HeaderName = "x-api-key";

    private readonly byte[] _expectedHash;

    public ApiKeyValidator(IConfiguration configuration)
    {
        var key = configuration["ApiKey"];
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException("ApiKey is not set.");
        }

        _expectedHash = Hash(key);
    }

    // Comparing hashes in fixed time gives no hint about how much of a guess was right.
    public bool IsValid(string? candidate) =>
        candidate is not null && CryptographicOperations.FixedTimeEquals(Hash(candidate), _expectedHash);

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}

public sealed class ApiKeyFilter(ApiKeyValidator validator) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var key = context.HttpContext.Request.Headers[ApiKeyValidator.HeaderName].FirstOrDefault();
        return validator.IsValid(key) ? await next(context) : TypedResults.Unauthorized();
    }
}
