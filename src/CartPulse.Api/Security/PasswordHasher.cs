using Microsoft.Extensions.Configuration;

namespace CartPulse.Api.Security;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}

public sealed class PasswordHasher : IPasswordHasher
{
    private const int DefaultWorkFactor = 12;
    private const int MinWorkFactor = 4;
    private const int MaxWorkFactor = 16;

    private readonly int _workFactor;

    public PasswordHasher(IConfiguration configuration)
    {
        var configured = configuration.GetValue<int?>("PasswordPolicy:BcryptWorkFactor") ?? DefaultWorkFactor;
        if (configured < MinWorkFactor || configured > MaxWorkFactor)
        {
            throw new InvalidOperationException(
                $"PasswordPolicy:BcryptWorkFactor must be between {MinWorkFactor} and {MaxWorkFactor}.");
        }
        _workFactor = configured;
    }

    public string Hash(string password)
    {
        if (string.IsNullOrEmpty(password))
        {
            throw new ArgumentException("Password must not be empty.", nameof(password));
        }
        return BCrypt.Net.BCrypt.HashPassword(password, _workFactor);
    }

    public bool Verify(string password, string hash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(hash))
        {
            return false;
        }
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }
}
