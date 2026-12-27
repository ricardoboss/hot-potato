using HotPotato.Playground.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<Bootstrap>("#playground-bootstrap");
builder.RootComponents.RegisterForJavaScript<Editor>("hotpotato-playground");
await builder.Build().RunAsync();
