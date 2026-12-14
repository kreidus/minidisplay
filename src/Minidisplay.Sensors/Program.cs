using Minidisplay.Sensors;

// Lancé comme service Windows : démarre avec le PC, en compte système.
// Lancé à la main (invite de commandes administrateur) : s'exécute dans la console, utile pour tester.
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "MinidisplaySensors");
builder.Services.AddHostedService<SensorWorker>();
await builder.Build().RunAsync();
