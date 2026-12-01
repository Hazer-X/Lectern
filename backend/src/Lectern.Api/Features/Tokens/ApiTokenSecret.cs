using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Lectern.Api.Features.Tokens;

/// <summary>Creates personal API tokens and hashes them. Only the hash is ever stored.</summary>
public static class ApiTokenSecret
{
    /// <summary>Makes tokens recognisable (e.g. by secret scanners) if one leaks.</summary>
    public const string Prefix = "lec_";

    public static (string Token, byte[] Hash) Create()
    {
        var token = Prefix + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        return (token, Hash(token));
    }

    public static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
