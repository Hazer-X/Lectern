using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Net.Http.Headers;
using static Lectern.Api.Features.Articles.ArticleEndpoints;

namespace Lectern.Api.Features.Articles;

/// <summary>Validators for an article's content, so a client can revalidate its copy without downloading it again.</summary>
internal static class ContentETag
{
    /// <summary>A hash of everything the answer carries: any change to the stored article changes the tag.</summary>
    public static EntityTagHeaderValue For(ArticleContentResponse content)
    {
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(content));
        return new EntityTagHeaderValue($"\"{Base64Url.EncodeToString(hash.AsSpan(0, 16))}\"");
    }

    /// <summary>True when the request's If-None-Match names <paramref name="etag"/> (or is "*").</summary>
    public static bool Matches(HttpRequest request, EntityTagHeaderValue etag) =>
        request.GetTypedHeaders().IfNoneMatch.Any(candidate =>
            candidate.Equals(EntityTagHeaderValue.Any) || candidate.Compare(etag, useStrongComparison: false));
}
