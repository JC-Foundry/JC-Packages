using JC.CLI.Helpers;
using JC.CLI.Models;
using Xunit;

namespace JC.CLI.Tests;

public class LinkRewriterTests
{
    private const string Repository = "https://github.com/JC-Foundry/JC-Packages";

    private static readonly Guide Guide = new("", "Documentation/JC.Core/Setup.md", "JC.Core/Setup.md");

    private static readonly Dictionary<string, string> OutputPaths = new()
    {
        ["Documentation/JC.Core/Setup.md"] = "JC.Core/Setup.md",
        ["Documentation/JC.Core/Guide.md"] = "JC.Core/Guide.md",
        ["Documentation/JC.Tenancy/Setup.md"] = "INDEX.md",
        ["Documentation/JC.Web/UI-API.md"] = "JC.Web/UI-API.md",
        ["Documentation/JC.Github/Setup.md"] = "JC.Github/8.2.1/Setup.md"
    };

    private static string Rewrite(string markdown, string? commit = "abc") =>
        LinkRewriter.Rewrite(markdown, Guide, new RestoredPackage("JC.Core", "1.0.0", [], Repository, commit, [Guide], []), OutputPaths);

    [Theory]
    [InlineData("[a](Guide.md)")]
    [InlineData("[a](Guide.md#part)")]
    [InlineData("[a](#part)")]
    [InlineData("[a](../JC.Web/UI-API.md)")]
    [InlineData("[a](https://example.com/x.md)")]
    [InlineData("`[a](../Missing.md)`")]
    [InlineData("```\n[a](../Missing.md)\n```")]
    public void Leaves_working_links_and_code_alone(string markdown) => Assert.Equal(markdown, Rewrite(markdown));

    [Theory]
    [InlineData("[a](../../README.md#installation)", "[a](" + Repository + "/blob/abc/README.md#installation)")]
    [InlineData("[`X<T>()`](../JC.CAP/API.md)", "[`X<T>()`](" + Repository + "/blob/abc/Documentation/JC.CAP/API.md)")]
    [InlineData("[a](../JC.Github/Setup.md)", "[a](../JC.Github/8.2.1/Setup.md)")]
    [InlineData("[a](" + Repository + "/blob/master/Documentation/JC.Core/Guide.md#x)", "[a](Guide.md#x)")]
    [InlineData("[a](" + Repository + "/blob/master/LICENSE)", "[a](" + Repository + "/blob/abc/LICENSE)")]
    [InlineData("[a](" + Repository + "/tree/master/JC.Web)", "[a](" + Repository + "/tree/abc/JC.Web)")]
    [InlineData("[a](../JC.Tenancy/Setup.md#part)", "[a](../INDEX.md)")]
    [InlineData("[a](../../../outside.md)", "a (link unavailable)")]
    [InlineData("```\n[a](x.md)\n```\n[a](../../README.md)", "```\n[a](x.md)\n```\n[a](" + Repository + "/blob/abc/README.md)")]
    public void Rewrites_links_that_would_break(string markdown, string expected) => Assert.Equal(expected, Rewrite(markdown));

    [Fact]
    public void Never_falls_back_to_master_without_a_commit() =>
        Assert.Equal("a (link unavailable)", Rewrite("[a](../../README.md)", commit: null));
}
