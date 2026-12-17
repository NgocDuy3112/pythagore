using Pythagore.Judge;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<JudgeWorker>();

var host = builder.Build();
host.Run();
