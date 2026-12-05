using BibleReader.Core;
using BibleReader.Web;
using BibleReader.Web.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var catalog = BookCatalog.Load();
builder.Services.AddSingleton(catalog);
builder.Services.AddSingleton(new ReadingPlanService(catalog));
builder.Services.AddSingleton<LocalReadingPlanStore>();
builder.Services.AddSingleton<ReadingSession>();

await builder.Build().RunAsync();
