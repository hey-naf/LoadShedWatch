using LoadShedWatch.Service;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "LoadShedWatch");
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
