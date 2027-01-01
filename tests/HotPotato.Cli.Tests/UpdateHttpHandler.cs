namespace HotPotato.Cli.Tests;

internal sealed class UpdateHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
	public int Requests { get; private set; }

	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		Requests++;
		return Task.FromResult(respond(request));
	}
}
