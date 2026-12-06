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
var plans = new ReadingPlanService(catalog);
builder.Services.AddSingleton(plans);
builder.Services.AddSingleton(new BookmarkShare(catalog, plans));
builder.Services.AddSingleton(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddSingleton<SyncClient>();
builder.Services.AddSingleton<DeviceSync>();
builder.Services.AddSingleton<LocalReadingPlanStore>();
builder.Services.AddSingleton<ReadingSession>();

await builder.Build().RunAsync();
