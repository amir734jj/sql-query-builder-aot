// This file is part of SqlQueryBuilderAot.

using Havit.Blazor.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using SqlQueryBuilderAot.Demo.UI;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.Services.AddHxServices();
await builder.Build().RunAsync();
