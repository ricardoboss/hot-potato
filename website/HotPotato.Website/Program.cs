using HotPotato.Website.Build;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.StaticFiles;

var website = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../"));
var areaIndex = Array.IndexOf(args, "--area");
var area = areaIndex < 0 ? null : areaIndex + 1 < args.Length ? args[areaIndex + 1] : "";
if (area is not (null or "cli" or "sdk"))
	throw new ArgumentException("--area must be cli or sdk.");

var output = await SiteBuilder.Build(website, args.Contains("--check", StringComparer.Ordinal), area);
Console.WriteLine($"Static website: {output}");

if (args.Contains("--serve", StringComparer.Ordinal))
{
	var builder = WebApplication.CreateBuilder();
	var app = builder.Build();
	var files = new PhysicalFileProvider(output);
	var requestPath = area is null ? "" : "/" + area + "/v" +
		File.ReadAllText(Path.Combine(website, "..", area == "sdk" ? "sdk/VERSION" : "VERSION")).Trim();
	app.UseDefaultFiles(new DefaultFilesOptions
	{
		FileProvider = files,
		RequestPath = requestPath,
	});
	var types = new FileExtensionContentTypeProvider
	{
		Mappings =
		{
			[".dat"] = "application/octet-stream",
		},
	};
	app.UseStaticFiles(new StaticFileOptions
	{
		FileProvider = files,
		RequestPath = requestPath,
		ContentTypeProvider = types,
	});
	await app.RunAsync("http://127.0.0.1:4322");
}
