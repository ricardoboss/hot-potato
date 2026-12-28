using HotPotato.Website.Build;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.StaticFiles;

var website = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../"));
var output = await SiteBuilder.Build(website, args.Contains("--check", StringComparer.Ordinal));
Console.WriteLine($"Static website: {output}");

if (args.Contains("--serve", StringComparer.Ordinal))
{
	var builder = WebApplication.CreateBuilder();
	var app = builder.Build();
	var files = new PhysicalFileProvider(output);
	app.UseDefaultFiles(new DefaultFilesOptions
	{
		FileProvider = files,
	});
	var types = new FileExtensionContentTypeProvider();
	types.Mappings[".dat"] = "application/octet-stream";
	app.UseStaticFiles(new StaticFileOptions
	{
		FileProvider = files,
		ContentTypeProvider = types,
	});
	await app.RunAsync("http://127.0.0.1:4322");
}
