using FwLiteShared.Auth;
using FwLiteShared.Projects;

namespace FwLiteShared.Tests.Projects;

public class OpenProjectRequestTests
{
    private const string Id = "0f8fad5b-d9cb-469f-a165-70867728950e";
    private static readonly LexboxServer Lexbox = new(new("https://lexbox.org"), "Lexbox");
    private static readonly LexboxServer Local = new(new("https://localhost:3050"), "Local");
    private static readonly LexboxServer[] Servers = [Lexbox, Local];

    [Theory]
    [InlineData($"https://lexbox.org/open/{Id}")]
    [InlineData($"HTTPS://LEXBOX.ORG/open/{Id}")]
    [InlineData($"https://lexbox.org:443/open/{Id}")]
    [InlineData($"https://lexbox.org/open/{Id}?fbclid=added-by-a-chat-app#part")]
    [InlineData("https://lexbox.org/open/0F8FAD5B-D9CB-469F-A165-70867728950E")]
    public void ReadsALink(string link)
    {
        OpenProjectRequest.TryParse(link, Servers, out var request).Should().BeTrue();
        request.Should().Be(new OpenProjectRequest(Lexbox, new Guid(Id)));
    }

    [Fact]
    public void ReadsItsOwnLink()
    {
        var request = new OpenProjectRequest(Local, new Guid(Id));
        request.Link.Should().Be($"https://localhost:3050/open/{Id}");
        OpenProjectRequest.TryParse(request.Link, Servers, out var read).Should().BeTrue();
        read.Should().Be(request);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(Id)]
    [InlineData($"/open/{Id}")]
    [InlineData($"http://lexbox.org/open/{Id}")]
    [InlineData($"javascript:alert('https://lexbox.org/open/{Id}')")]
    [InlineData($"file:///open/{Id}")]
    [InlineData($"https://example.org/open/{Id}")]
    [InlineData($"https://lexbox.org.example.org/open/{Id}")]
    [InlineData($"https://lexbox.org@example.org/open/{Id}")]
    [InlineData($"https://someone@lexbox.org/open/{Id}")]
    [InlineData($"https://example.org\\@lexbox.org/open/{Id}")]
    [InlineData($"https://lexbox.org:444/open/{Id}")]
    [InlineData($"https://localhost/open/{Id}")]
    [InlineData("https://lexbox.org/open/")]
    [InlineData("https://lexbox.org/open/some-code")]
    [InlineData("https://lexbox.org/open/00000000-0000-0000-0000-000000000000")]
    [InlineData($"https://lexbox.org/open/{{{Id}}}")]
    [InlineData($"https://lexbox.org/open/{Id}/../../join")]
    [InlineData($"https://lexbox.org/open/{Id}/browse")]
    [InlineData($"https://lexbox.org/open/%2e%2e/{Id}")]
    [InlineData($"https://lexbox.org/join#{Id}")]
    [InlineData($"https://lexbox.org/project/{Id}")]
    public void IgnoresAnythingElse(string? link)
    {
        OpenProjectRequest.TryParse(link, Servers, out var request).Should().BeFalse();
        request.Should().BeNull();
    }

    [Fact]
    public void IgnoresAVeryLongLink()
    {
        var link = $"https://lexbox.org/open/{Id}?{new string('x', 100_000)}";
        OpenProjectRequest.TryParse(link, Servers, out _).Should().BeFalse();
        OpenProjectRequest.GetLinkFromReferrer("open=" + link).Should().BeNull();
    }

    [Theory]
    [InlineData($"open=https%3A%2F%2Flexbox.org%2Fopen%2F{Id}", $"https://lexbox.org/open/{Id}")]
    [InlineData($"utm_source=x&open=https%3A%2F%2Flexbox.org%2Fopen%2F{Id}", $"https://lexbox.org/open/{Id}")]
    [InlineData("utm_source=google-play&utm_medium=organic", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void FindsTheLinkInAReferrer(string? referrer, string? link)
    {
        OpenProjectRequest.GetLinkFromReferrer(referrer).Should().Be(link);
    }
}
