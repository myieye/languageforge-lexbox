using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using LexBoxApi.Auth;
using Microsoft.Extensions.Options;

namespace LexBoxApi.Services.ProjectLinks;

/// <summary>
/// The key in a project link: the link's id and a signature of it. It can be made again from the id,
/// so the database holds nothing that opens a project. Changing the server's secret ends all keys, but
/// someone who opened a link before can still join until the link ends.
/// </summary>
public class ProjectLinkKeys(IOptions<JwtOptions> jwtOptions)
{
    private const int IdLength = 16;
    private const int SignatureLength = 16;
    private static readonly int KeyLength = Base64Url.GetEncodedLength(IdLength + SignatureLength);

    // has its own label, so that nothing else signed with the server's secret is ever valid here
    private readonly byte[] _signingKey = HKDF.DeriveKey(HashAlgorithmName.SHA256,
        Encoding.UTF8.GetBytes(jwtOptions.Value.Secret),
        outputLength: 32,
        info: "lexbox project link v1"u8.ToArray());

    public string Create(Guid linkId)
    {
        var id = linkId.ToByteArray(bigEndian: true);
        return Base64Url.EncodeToString([..id, ..Sign(id)]);
    }

    public Guid? ReadLinkId(string? key)
    {
        if (key is null || key.Length != KeyLength || !Base64Url.IsValid(key)) return null;
        var bytes = Base64Url.DecodeFromChars(key);
        if (bytes.Length != IdLength + SignatureLength) return null;
        var id = bytes.AsSpan(0, IdLength);
        if (!CryptographicOperations.FixedTimeEquals(bytes.AsSpan(IdLength), Sign(id))) return null;
        return new Guid(id, bigEndian: true);
    }

    private ReadOnlySpan<byte> Sign(ReadOnlySpan<byte> id)
    {
        return HMACSHA256.HashData(_signingKey, id).AsSpan(0, SignatureLength);
    }
}
