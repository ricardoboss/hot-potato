using System.IO.Compression;
using System.Text.Json;
using HotPotato.Syntax;
using NUnit.Framework;

namespace HotPotato.Tooling.Tests;

public sealed class MermaidTests
{
    [Test]
    public void ExportsStableTreeAndEscapesLabels()
    {
        var root = new HotPotatoParserService().Parse("string F() { return \"a#b\"; }").Root;
        var diagram = MermaidTreeWriter.Write(root);
        Assert.That(diagram, Does.StartWith("flowchart TD\n"));
        Assert.That(diagram, Does.Contain("n0[\"compilationUnit\"]"));
        Assert.That(diagram, Does.Contain("n0 --> n1"));
        Assert.That(diagram, Does.Contain("#34;a#35;b#34;"));
        Assert.That(MermaidTreeWriter.Write(root), Is.EqualTo(diagram));
    }

    [Test]
    public void MermaidUrlRoundTripsCompressedDiagram()
    {
        const string diagram = "flowchart TD\n    n0 --> n1\n";
        var url = MermaidLiveUrl.Encode(diagram);
        const string prefix = "https://mermaid.live/edit#pako:";
        Assert.That(url, Does.StartWith(prefix));
        var payload = url[prefix.Length..].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight((payload.Length + 3) / 4 * 4, '=');
        using var bytes = new MemoryStream(Convert.FromBase64String(payload));
        using var decoded = new ZLibStream(bytes, CompressionMode.Decompress);
        using var json = JsonDocument.Parse(decoded);
        Assert.That(json.RootElement.GetProperty("code").GetString(), Is.EqualTo(diagram));
        Assert.That(json.RootElement.GetProperty("mermaid").GetProperty("securityLevel").GetString(), Is.EqualTo("strict"));
    }
}
