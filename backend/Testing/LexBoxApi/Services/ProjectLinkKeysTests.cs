using System.Security.Cryptography;
using System.Text;
using LexBoxApi.Auth;
using LexBoxApi.Services.ProjectLinks;
using Microsoft.Extensions.Options;

namespace Testing.LexBoxApi.Services;

public class ProjectLinkKeysTests
{
    private static ProjectLinkKeys KeysFor(string secret)
    {
        return new ProjectLinkKeys(Options.Create(new JwtOptions
        {
            Secret = secret,
            Lifetime = default,
            EmailJwtLifetime = default,
            SendReceiveJwtLifetime = default,
            SendReceiveRefreshJwtLifetime = default,
            RefreshLifetime = default,
            ClockSkew = default,
        }));
    }

    private readonly ProjectLinkKeys _keys = KeysFor("a secret for these tests, long enough");

    [Fact]
    public void ReadsTheLinkFromItsKey()
    {
        var linkId = Guid.NewGuid();
        var key = _keys.Create(linkId);

        key.Should().MatchRegex("^[A-Za-z0-9_-]{43}$");
        _keys.Create(linkId).Should().Be(key, "a manager can show the same QR code again");
        _keys.ReadLinkId(key).Should().Be(linkId);
    }

    [Fact]
    public void RefusesAChangedKey()
    {
        var key = _keys.Create(Guid.NewGuid());
        for (var i = 0; i < 42; i++) // the last character also has unused bits
        {
            var changed = key[..i] + (key[i] == 'A' ? 'B' : 'A') + key[(i + 1)..];
            _keys.ReadLinkId(changed).Should().BeNull("character {0} was changed", i);
        }
    }

    [Fact]
    public void RefusesTheSignatureOfAnotherLink()
    {
        var one = _keys.Create(Guid.NewGuid());
        var other = _keys.Create(Guid.NewGuid());
        _keys.ReadLinkId(one[..21] + other[21..]).Should().BeNull();
    }

    [Fact]
    public void RefusesAKeyMadeWithAnotherSecret()
    {
        _keys.ReadLinkId(KeysFor("another secret, also long enough").Create(Guid.NewGuid())).Should().BeNull();
    }

    [Fact]
    public void RefusesASignatureMadeWithTheSecretItself()
    {
        var id = Guid.NewGuid().ToByteArray(bigEndian: true);
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes("a secret for these tests, long enough"), id);
        var key = System.Buffers.Text.Base64Url.EncodeToString([..id, ..signature[..16]]);
        _keys.ReadLinkId(key).Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!")]
    [InlineData("                                           ")]
    [InlineData("ééééééééééééééééééééééééééééééééééééééééééé")]
    public void RefusesAnythingElse(string? key)
    {
        _keys.ReadLinkId(key).Should().BeNull();
    }
}
