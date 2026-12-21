using System.Text.Json;
using System.Text.Json.Serialization;
using LangNghe.AI;
using LangNghe.Core.Algorithms;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Common;
using LangNghe.Core.Engine;
using LangNghe.Core.Events;
using LangNghe.Core.Views;
using LangNghe.Infrastructure.Config;
using LangNghe.Infrastructure.Persistence;
using LangNghe.Server.Application;
using LangNghe.Server.Hubs;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// 1. Load external game rules via relative paths (default + fast-game variants)
var configLoader = new JsonConfigLoader();
IReadOnlyDictionary<string, GameConfig> configVariants = configLoader.LoadVariants();
GameConfig gameConfig = configVariants["default"];

// 2. Composition Root registrations (Live OCP Factories + Observer Bus + Core + AI + SQLite Infrastructure)
HuongUocFactory huongUocFactory = HuongUocFactory.CreateDefault();
BotFactory botFactory = BotFactory.CreateDefault();
var saveSerializer = new GameSaveSerializer();
var sqliteRepository = new SqliteGameRepository(SqliteGameRepository.DefaultRelativeDatabasePath, saveSerializer);
var eventBus = new GameEventBus();
var telemetryObserver = new MatchTelemetryObserver();
eventBus.Subscribe(telemetryObserver);

// Dynamically load external Live OCP plugins from plugins/*.dll (isolated AssemblyLoadContext)
PluginLoadResult pluginLoadResult = PluginLoader.LoadInto(
    huongUocFactory,
    botFactory,
    eventBus,
    builder.Environment.ContentRootPath);

builder.Services.AddSingleton(gameConfig);
builder.Services.AddSingleton(configVariants);
builder.Services.AddSingleton(huongUocFactory);
builder.Services.AddSingleton(botFactory);
builder.Services.AddSingleton(saveSerializer);
builder.Services.AddSingleton<IGameRepository>(sqliteRepository);
builder.Services.AddSingleton<IGameEventBus>(eventBus);
builder.Services.AddSingleton(telemetryObserver);
builder.Services.AddSingleton(pluginLoadResult);

builder.Services.AddSingleton<RiverGenerator>();
builder.Services.AddSingleton<LongestChainCalculator>();
builder.Services.AddSingleton<ScoringService>();
builder.Services.AddSingleton<LegalActionGenerator>();
builder.Services.AddSingleton(sp => new GameEngine(
    GameEngine.CreateDefaultHandlers(),
    sp.GetRequiredService<ScoringService>(),
    sp.GetRequiredService<IGameEventBus>()));
builder.Services.AddSingleton(sp => new GameSetup(
    sp.GetRequiredService<HuongUocFactory>(),
    sp.GetRequiredService<RiverGenerator>()));
builder.Services.AddSingleton<ViewBuilder>();
builder.Services.AddSingleton<EventFilter>();

builder.Services.AddSingleton<AuthService>();
builder.Services.AddSingleton<IGameBroadcaster, SignalRGameBroadcaster>();
builder.Services.AddSingleton<RoomManager>();

builder.Services.AddHostedService<TurnTimerService>();
builder.Services.AddHostedService<BotRunnerService>();

// 3. Configure ASP.NET Core Controllers & SignalR with camelCase JSON + string enums
static void ConfigureJson(JsonSerializerOptions options)
{
    options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.PropertyNameCaseInsensitive = true;
    options.Converters.Add(new JsonStringEnumConverter());
}

builder.Services.AddControllers()
    .AddJsonOptions(o => ConfigureJson(o.JsonSerializerOptions));

builder.Services.AddSignalR()
    .AddJsonProtocol(o => ConfigureJson(o.PayloadSerializerOptions));

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()
            .SetIsOriginAllowed(_ => true);
    });
});

WebApplication app = builder.Build();

app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();
app.MapHub<GameHub>("/hubs/game");
app.MapFallbackToFile("index.html");

app.Run();

// Expose entry point for WebApplicationFactory integration tests if needed
public partial class Program;
